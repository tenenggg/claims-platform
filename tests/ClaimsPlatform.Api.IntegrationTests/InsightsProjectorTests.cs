using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Insights;
using ClaimsPlatform.Api.Reference;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace ClaimsPlatform.Api.IntegrationTests;

// The projector against real PostgreSQL, fed with events from real Claim actions (no Kafka).
// Each test uses its own made-up market and officers, so the shared database's other data can't affect it.
[Collection(ApiCollection.Name)]
public sealed class InsightsProjectorTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Day1 = new(2025, 3, 10, 9, 0, 0, TimeSpan.Zero);

    private readonly Market _market = new(Guid.NewGuid(), $"X{Guid.NewGuid().ToString("N")[..6]}", "Test market", "XTS", "UTC");
    private readonly User _claimant = new(Guid.NewGuid(), "Test Claimant", "claimant@example.test", Role.Claimant, null);
    private readonly User _manager = new(Guid.NewGuid(), "Test Manager", "manager@example.test", Role.Manager, null);
    private User Officer(string name) => new(Guid.NewGuid(), name, $"{name}@example.test", Role.Officer, _market.Id);

    [Fact]
    public async Task A_claim_moves_through_workload_exposure_and_performance_as_it_progresses()
    {
        var officer = Officer("one");
        var claim = Claim.Submit(1, _claimant, _market, ClaimLine.Motor, IncidentType.Collision, new DateOnly(2025, 3, 1),
            "d", "l", 1000m, "POL-1", "AB1", null, Guid.NewGuid(), "hash", Day1);
        await ApplyAsync(claim);
        (await WorkloadAsync(OfficerWorkload.Unassigned, ClaimStatus.Submitted)).ShouldBe(1);
        (await ExposureAsync(ClaimStatus.Submitted)).ShouldBe((1, 1000m));

        claim.PickUp(officer, Day1);
        await ApplyAsync(claim);
        (await WorkloadAsync(OfficerWorkload.Unassigned, ClaimStatus.Submitted)).ShouldBe(0);
        (await WorkloadAsync(officer.Id, ClaimStatus.UnderReview)).ShouldBe(1);
        (await ExposureAsync(ClaimStatus.Submitted)).ShouldBe((0, 0m));
        (await ExposureAsync(ClaimStatus.UnderReview)).ShouldBe((1, 1000m));

        claim.UpdateReserve(officer, 800m, "Quote", Day1);
        await ApplyAsync(claim);
        (await ExposureAsync(ClaimStatus.UnderReview)).ShouldBe((1, 800m)); // only the total moves

        claim.Approve(officer, 700m, null, Day1.AddDays(2));
        await ApplyAsync(claim);
        (await WorkloadAsync(officer.Id, ClaimStatus.UnderReview)).ShouldBe(0);
        (await WorkloadAsync(officer.Id, ClaimStatus.Approved)).ShouldBe(1); // approved but unpaid is still open
        (await ExposureAsync(ClaimStatus.UnderReview)).ShouldBe((0, 0m));
        (await ExposureAsync(ClaimStatus.Approved)).ShouldBe((1, 700m));

        claim.Settle(officer, Day1.AddDays(3));
        await ApplyAsync(claim);
        (await WorkloadAsync(officer.Id, ClaimStatus.Approved)).ShouldBe(0);
        (await ExposureAsync(ClaimStatus.Approved)).ShouldBe((0, 0m));

        await using var db = postgres.NewDbContext();
        var days = await db.OfficerDailyPerformance.Where(p => p.OfficerId == officer.Id).OrderBy(p => p.Date).ToListAsync();
        days.Count.ShouldBe(2);
        (days[0].Date, days[0].DecisionCount, days[0].ApprovedCount, days[0].ClosedCount).ShouldBe((new DateOnly(2025, 3, 12), 1, 1, 0));
        days[0].TotalDecisionSeconds.ShouldBe((long)TimeSpan.FromDays(2).TotalSeconds);
        (days[1].Date, days[1].ClosedCount, days[1].DecisionCount).ShouldBe((new DateOnly(2025, 3, 13), 1, 0));
    }

    [Fact]
    public async Task Reassigning_moves_the_claim_between_officers()
    {
        var (first, second) = (Officer("first"), Officer("second"));
        var claim = Submitted(500m);
        claim.PickUp(first, Day1);
        claim.RequestInfo(first, "Photos please", Day1);
        await ApplyAsync(claim);
        (await WorkloadAsync(first.Id, ClaimStatus.InfoRequested)).ShouldBe(1);

        claim.Assign(_manager, second, Day1);
        await ApplyAsync(claim);

        (await WorkloadAsync(first.Id, ClaimStatus.InfoRequested)).ShouldBe(0);
        (await WorkloadAsync(second.Id, ClaimStatus.InfoRequested)).ShouldBe(1);
        (await ExposureAsync(ClaimStatus.InfoRequested)).ShouldBe((1, 500m));
    }

    [Fact]
    public async Task Rejecting_closes_the_claim_and_counts_a_decision()
    {
        var officer = Officer("rejecter");
        var claim = Submitted(300m);
        claim.PickUp(officer, Day1);
        claim.RequestInfo(officer, "Photos please", Day1);
        claim.Reject(officer, RejectionReason.InsufficientEvidence, "No reply", Day1.AddDays(1));
        await ApplyAsync(claim);

        (await WorkloadAsync(officer.Id, ClaimStatus.InfoRequested)).ShouldBe(0);
        (await ExposureAsync(ClaimStatus.InfoRequested)).ShouldBe((0, 0m));
        await using var db = postgres.NewDbContext();
        var day = await db.OfficerDailyPerformance.SingleAsync(p => p.OfficerId == officer.Id);
        (day.DecisionCount, day.RejectedCount, day.ApprovedCount, day.ClosedCount).ShouldBe((1, 1, 0, 1));
    }

    [Fact]
    public async Task The_same_event_applied_twice_is_counted_once()
    {
        var claim = Submitted(250m);
        var submitted = claim.PendingEvents.Single();

        using var scope = postgres.Api.Services.CreateScope();
        var projector = scope.ServiceProvider.GetRequiredService<InsightsProjector>();
        (await projector.ApplyAsync(submitted, CancellationToken.None)).ShouldBeTrue();
        using var scope2 = postgres.Api.Services.CreateScope();
        (await scope2.ServiceProvider.GetRequiredService<InsightsProjector>().ApplyAsync(submitted, CancellationToken.None)).ShouldBeFalse();

        (await ExposureAsync(ClaimStatus.Submitted)).ShouldBe((1, 250m));
        (await WorkloadAsync(OfficerWorkload.Unassigned, ClaimStatus.Submitted)).ShouldBe(1);
    }

    private Claim Submitted(decimal amount) =>
        Claim.Submit(1, _claimant, _market, ClaimLine.Property, IncidentType.Storm, new DateOnly(2025, 3, 1),
            "d", "l", amount, "POL-1", null, "1 Test Road", Guid.NewGuid(), "hash", Day1);

    // Applies the claim's pending events in order, each in its own scope as the consumer does.
    private async Task ApplyAsync(Claim claim)
    {
        foreach (var e in claim.PendingEvents)
        {
            using var scope = postgres.Api.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<InsightsProjector>().ApplyAsync(e, CancellationToken.None);
        }
        claim.ClearPendingEvents();
    }

    private async Task<int> WorkloadAsync(Guid officerId, ClaimStatus status)
    {
        await using var db = postgres.NewDbContext();
        return await db.OfficerWorkloads.Where(w => w.MarketCode == _market.Code && w.OfficerId == officerId && w.Status == status)
            .SumAsync(w => w.OpenCount);
    }

    private async Task<(int, decimal)> ExposureAsync(ClaimStatus status)
    {
        await using var db = postgres.NewDbContext();
        var row = await db.MarketExposures.SingleOrDefaultAsync(x => x.MarketCode == _market.Code && x.Status == status);
        return row is null ? (0, 0m) : (row.ClaimCount, row.ReserveTotal);
    }
}
