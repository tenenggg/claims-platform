using System.Net;
using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Insights;
using ClaimsPlatform.Api.Reference;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace ClaimsPlatform.Api.IntegrationTests;

// Dashboard endpoints: who can see what, validation and response shapes. Read tables are filled by calling
// the projector directly. Other tests share the database, so workload and exposure are checked as changes
// from a reading taken first.
[Collection(ApiCollection.Name)]
public sealed class InsightsEndpointTests(PostgresFixture postgres)
{
    private ApiFactory Api => postgres.Api;

    [Fact]
    public async Task Officers_see_their_own_market_and_get_403_for_another()
    {
        using var officer = await Api.ClientForAsync(SeedData.Users.OfficerC1);

        var workload = await (await officer.GetAsync("/api/insights/workload")).ReadAsync<List<MarketWorkloadView>>();
        workload.ShouldHaveSingleItem().MarketCode.ShouldBe("MKT-C");
        (await officer.GetAsync("/api/insights/workload?market=MKT-C")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await officer.GetAsync("/api/insights/workload?market=MKT-A")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await officer.GetAsync("/api/insights/performance?market=MKT-A")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var performance = await (await officer.GetAsync("/api/insights/performance")).ReadAsync<List<OfficerPerformanceView>>();
        performance.ShouldAllBe(p => p.MarketCode == "MKT-C");
    }

    [Fact]
    public async Task Exposure_is_for_managers_only_and_dashboards_are_not_for_claimants()
    {
        using var officer = await Api.ClientForAsync(SeedData.Users.OfficerA1);
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);

        (await officer.GetAsync("/api/insights/exposure")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await claimant.GetAsync("/api/insights/workload")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await claimant.GetAsync("/api/insights/performance")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Api.CreateClient().GetAsync("/api/insights/workload")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("/api/insights/performance?from=2025-02-02&to=2025-02-01", "from")]
    [InlineData("/api/insights/workload?market=MKT-Z", "market")]
    [InlineData("/api/insights/performance?market=MKT-Z", "market")]
    [InlineData("/api/insights/exposure?market=MKT-Z", "market")]
    [InlineData("/api/insights/exposure?line=Marine", "line")]
    public async Task Bad_filters_are_rejected(string url, string field)
    {
        using var manager = await Api.ClientForAsync(SeedData.Users.ManagerOne);

        var response = await manager.GetAsync(url);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ErrorFieldsAsync()).ShouldContain(field);
    }

    [Fact]
    public async Task Managers_see_every_market_with_its_officers()
    {
        using var manager = await Api.ClientForAsync(SeedData.Users.ManagerOne);

        var workload = await (await manager.GetAsync("/api/insights/workload")).ReadAsync<List<MarketWorkloadView>>();

        workload.Select(w => w.MarketCode).ShouldBe(["MKT-A", "MKT-B", "MKT-C", "MKT-D", "MKT-E", "MKT-F"]);
        workload.Single(w => w.MarketCode == "MKT-A").Officers.Select(o => o.Officer.Id)
            .ShouldBe([SeedData.Users.OfficerA1, SeedData.Users.OfficerA2], ignoreOrder: true);
    }

    [Fact]
    public async Task Workload_exposure_and_performance_reflect_applied_events()
    {
        using var manager = await Api.ClientForAsync(SeedData.Users.ManagerOne);
        var workloadBefore = await OfficerOpenAsync(manager, ClaimStatus.Approved);
        var exposureBefore = await (await manager.GetAsync("/api/insights/exposure?market=MKT-E&line=Property")).ReadAsync<ExposureView>();

        // A claim in MKT-E approved by Officer E1 on a date no other test uses.
        await using (var db = postgres.NewDbContext())
        {
            var market = await db.Markets.SingleAsync(m => m.Code == "MKT-E");
            var claimant = await db.Users.SingleAsync(u => u.Id == SeedData.Users.ClaimantOne);
            var officer = await db.Users.SingleAsync(u => u.Id == SeedData.Users.OfficerE1);
            var submittedAt = new DateTimeOffset(2025, 1, 14, 12, 0, 0, TimeSpan.Zero);
            var claim = Claim.Submit(1, claimant, market, ClaimLine.Property, IncidentType.Storm, new DateOnly(2025, 1, 10),
                "d", "l", 900m, "POL-9", null, "9 Test Road", Guid.NewGuid(), "hash", submittedAt);
            claim.PickUp(officer, submittedAt);
            claim.Approve(officer, 600m, null, submittedAt.AddHours(30));
            foreach (var e in claim.PendingEvents)
            {
                using var scope = Api.Services.CreateScope();
                await scope.ServiceProvider.GetRequiredService<InsightsProjector>().ApplyAsync(e, CancellationToken.None);
            }
        }

        (await OfficerOpenAsync(manager, ClaimStatus.Approved)).ShouldBe(workloadBefore + 1);

        var exposure = await (await manager.GetAsync("/api/insights/exposure?market=MKT-E&line=Property")).ReadAsync<ExposureView>();
        var approved = exposure.Items.Single(x => x.Status == ClaimStatus.Approved);
        approved.Currency.ShouldBe("AUD");
        approved.ClaimCount.ShouldBe(CountOf(exposureBefore, ClaimStatus.Approved) + 1);
        exposure.TotalsByCurrency.ShouldHaveSingleItem().ShouldBe(new CurrencyTotal("AUD", exposure.Items.Sum(x => x.ReserveTotal)));
        exposure.TotalsByCurrency[0].ReserveTotal.ShouldBe(exposureBefore.TotalsByCurrency.Sum(t => t.ReserveTotal) + 600m);

        var performance = await (await manager.GetAsync("/api/insights/performance?market=MKT-E&from=2025-01-15&to=2025-01-15"))
            .ReadAsync<List<OfficerPerformanceView>>();
        var e1 = performance.Single(p => p.Officer.Id == SeedData.Users.OfficerE1);
        (e1.ApprovedCount, e1.RejectedCount, e1.ClosedCount, e1.AvgDaysToDecision).ShouldBe((1, 0, 0, 1.25m));
    }

    [Fact]
    public async Task Average_days_to_decision_is_null_when_there_are_no_decisions()
    {
        using var manager = await Api.ClientForAsync(SeedData.Users.ManagerOne);

        var performance = await (await manager.GetAsync("/api/insights/performance?from=2020-01-01&to=2020-01-31"))
            .ReadAsync<List<OfficerPerformanceView>>();

        performance.Count.ShouldBe(7); // every seeded officer, including those with nothing to report
        performance.ShouldAllBe(p => p.AvgDaysToDecision == null && p.ClosedCount == 0);
    }

    private static async Task<int> OfficerOpenAsync(HttpClient manager, ClaimStatus status)
    {
        var workload = await (await manager.GetAsync("/api/insights/workload?market=MKT-E")).ReadAsync<List<MarketWorkloadView>>();
        return workload.Single().Officers.Single(o => o.Officer.Id == SeedData.Users.OfficerE1).OpenByStatus.GetValueOrDefault(status);
    }

    private static int CountOf(ExposureView view, ClaimStatus status) =>
        view.Items.SingleOrDefault(x => x.Status == status)?.ClaimCount ?? 0;
}
