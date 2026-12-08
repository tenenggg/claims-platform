using System.Net;
using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Infrastructure;
using ClaimsPlatform.Api.Reference;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace ClaimsPlatform.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class PickUpTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Queue_shows_unassigned_submitted_claims_in_the_officers_market_oldest_first()
    {
        using var claimant = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await postgres.Api.ClientForAsync(SeedData.Users.OfficerD1);
        var older = await SubmitAsync(claimant, "MKT-D");
        var newer = await SubmitAsync(claimant, "MKT-D");
        var elsewhere = await SubmitAsync(claimant, "MKT-E");

        var queue = await (await officer.GetAsync("/api/claims/queue")).ReadAsync<List<StaffClaimSummary>>();

        queue.ShouldAllBe(c => c.MarketCode == "MKT-D" && c.Status == ClaimStatus.Submitted && c.AssignedOfficer == null);
        queue.ShouldNotContain(c => c.Id == elsewhere.Id);
        var ids = queue.Select(c => c.Id).ToList();
        ids.IndexOf(older.Id).ShouldBeLessThan(ids.IndexOf(newer.Id));
    }

    [Fact]
    public async Task Pick_up_assigns_the_claim_and_moves_it_from_queue_to_assigned()
    {
        using var claimant = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await postgres.Api.ClientForAsync(SeedData.Users.OfficerA1);
        var claim = await SubmitAsync(claimant, "MKT-A");

        var response = await officer.PostAsync($"/api/claims/{claim.Id}/pick-up", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var view = await response.ReadAsync<StaffClaimView>();
        view.Status.ShouldBe(ClaimStatus.UnderReview);
        view.AssignedOfficer!.Id.ShouldBe(SeedData.Users.OfficerA1);
        view.History.Last().Action.ShouldBe(HistoryAction.PickedUp);
        view.History.Last().Actor.DisplayName.ShouldBe("Officer A1");

        var queue = await (await officer.GetAsync("/api/claims/queue")).ReadAsync<List<StaffClaimSummary>>();
        queue.ShouldNotContain(c => c.Id == claim.Id);
        var assigned = await (await officer.GetAsync("/api/claims/assigned")).ReadAsync<List<StaffClaimSummary>>();
        assigned.ShouldContain(c => c.Id == claim.Id);
    }

    [Fact]
    public async Task Picking_up_a_taken_claim_returns_409_invalid_transition()
    {
        using var claimant = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var first = await postgres.Api.ClientForAsync(SeedData.Users.OfficerA1);
        using var second = await postgres.Api.ClientForAsync(SeedData.Users.OfficerA2);
        var claim = await SubmitAsync(claimant, "MKT-A");
        await first.PostAsync($"/api/claims/{claim.Id}/pick-up", null);

        var response = await second.PostAsync($"/api/claims/{claim.Id}/pick-up", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.ReadAsync<ProblemDetails>()).Extensions["code"]!.ToString().ShouldBe("invalid_transition");
    }

    [Fact]
    public async Task Officer_from_another_market_gets_404()
    {
        using var claimant = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await postgres.Api.ClientForAsync(SeedData.Users.OfficerB1);
        var claim = await SubmitAsync(claimant, "MKT-A");

        (await officer.PostAsync($"/api/claims/{claim.Id}/pick-up", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("20000000-0000-0000-0000-000000000001")] // Claimant One
    [InlineData("20000000-0000-0000-0000-000000000091")] // Manager One
    public async Task Non_officers_get_403(string userId)
    {
        using var claimant = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var caller = await postgres.Api.ClientForAsync(Guid.Parse(userId));
        var claim = await SubmitAsync(claimant, "MKT-A");

        (await caller.PostAsync($"/api/claims/{claim.Id}/pick-up", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await caller.GetAsync("/api/claims/queue")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Stale_save_fails_the_row_version_check()
    {
        using var claimant = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        var claim = await SubmitAsync(claimant, "MKT-A");
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgres.ConnectionString).Options;
        await using var first = new AppDbContext(options);
        await using var second = new AppDbContext(options);
        var claimInFirst = await first.Claims.Include(c => c.Market).SingleAsync(c => c.Id == claim.Id);
        var claimInSecond = await second.Claims.Include(c => c.Market).SingleAsync(c => c.Id == claim.Id);

        claimInFirst.PickUp(await first.Users.SingleAsync(u => u.Id == SeedData.Users.OfficerA1), DateTimeOffset.UtcNow);
        await first.SaveChangesAsync();
        claimInSecond.PickUp(await second.Users.SingleAsync(u => u.Id == SeedData.Users.OfficerA2), DateTimeOffset.UtcNow);

        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task Two_officers_racing_for_one_claim_produce_one_winner()
    {
        using var claimant = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var a1 = await postgres.Api.ClientForAsync(SeedData.Users.OfficerA1);
        using var a2 = await postgres.Api.ClientForAsync(SeedData.Users.OfficerA2);
        var claim = await SubmitAsync(claimant, "MKT-A");

        var responses = await Task.WhenAll(
            a1.PostAsync($"/api/claims/{claim.Id}/pick-up", null),
            a2.PostAsync($"/api/claims/{claim.Id}/pick-up", null));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        var loser = responses.Single(r => r.StatusCode != HttpStatusCode.OK);
        loser.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await loser.ReadAsync<ProblemDetails>()).Extensions["code"]!.ToString()
            .ShouldBeOneOf("invalid_transition", "concurrency_conflict");
    }

    private static async Task<ClaimantClaimView> SubmitAsync(HttpClient claimant, string market) =>
        await (await claimant.SubmitAsync(TestApi.MotorClaim(market))).ReadAsync<ClaimantClaimView>();
}
