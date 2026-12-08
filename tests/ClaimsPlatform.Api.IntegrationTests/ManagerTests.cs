using System.Net;
using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Reference;
using Shouldly;

namespace ClaimsPlatform.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class ManagerTests(PostgresFixture postgres)
{
    private ApiFactory Api => postgres.Api;

    [Fact]
    public async Task Manager_assigns_a_submitted_claim()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var manager = await Api.ClientForAsync(SeedData.Users.ManagerOne);
        var claim = await (await claimant.SubmitAsync(TestApi.MotorClaim("MKT-F"))).ReadAsync<ClaimantClaimView>();

        var response = await manager.PostJsonAsync($"/api/claims/{claim.Id}/assign", new { officerId = SeedData.Users.OfficerF1 });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var view = await response.ReadAsync<StaffClaimView>();
        view.Status.ShouldBe(ClaimStatus.UnderReview);
        view.AssignedOfficer!.Id.ShouldBe(SeedData.Users.OfficerF1);
        view.History.Last().Action.ShouldBe(HistoryAction.Assigned);
    }

    [Fact]
    public async Task Manager_reassigns_a_claim_waiting_for_info_without_changing_status()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await Api.ClientForAsync(SeedData.Users.OfficerA1);
        using var manager = await Api.ClientForAsync(SeedData.Users.ManagerOne);
        var id = await ClaimActionTests.SubmitAndPickUpAsync(claimant, officer, "MKT-A");
        await officer.PostJsonAsync($"/api/claims/{id}/info-requests", new { message = "Please send photos." });

        var response = await manager.PostJsonAsync($"/api/claims/{id}/assign", new { officerId = SeedData.Users.OfficerA2 });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var view = await response.ReadAsync<StaffClaimView>();
        view.Status.ShouldBe(ClaimStatus.InfoRequested);
        view.AssignedOfficer!.Id.ShouldBe(SeedData.Users.OfficerA2);
        var entry = view.History.Last();
        entry.Action.ShouldBe(HistoryAction.Reassigned);
        entry.Note.ShouldBe("Reassigned from Officer A1 to Officer A2");
    }

    [Fact]
    public async Task Approved_claims_cant_be_reassigned()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await Api.ClientForAsync(SeedData.Users.OfficerA1);
        using var manager = await Api.ClientForAsync(SeedData.Users.ManagerOne);
        var id = await ClaimActionTests.SubmitAndPickUpAsync(claimant, officer, "MKT-A");
        await officer.PostJsonAsync($"/api/claims/{id}/approve", new { approvedAmount = 100m });

        var response = await manager.PostJsonAsync($"/api/claims/{id}/assign", new { officerId = SeedData.Users.OfficerA2 });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.ErrorCodeAsync()).ShouldBe("invalid_transition");
    }

    [Fact]
    public async Task Assigning_to_an_officer_in_another_market_returns_400()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var manager = await Api.ClientForAsync(SeedData.Users.ManagerOne);
        var claim = await (await claimant.SubmitAsync(TestApi.MotorClaim("MKT-A"))).ReadAsync<ClaimantClaimView>();

        var response = await manager.PostJsonAsync($"/api/claims/{claim.Id}/assign", new { officerId = SeedData.Users.OfficerB1 });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ErrorFieldsAsync()).ShouldContain("officerId");
    }

    [Fact]
    public async Task Search_filters_by_market_status_and_officer_and_pages()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantTwo);
        using var officer = await Api.ClientForAsync(SeedData.Users.OfficerE1);
        using var manager = await Api.ClientForAsync(SeedData.Users.ManagerOne);
        for (var i = 0; i < 3; i++)
        {
            await claimant.SubmitAsync(TestApi.MotorClaim("MKT-E"));
        }
        var pickedUp = await ClaimActionTests.SubmitAndPickUpAsync(claimant, officer, "MKT-E");

        var submitted = await (await manager.GetAsync("/api/claims?market=MKT-E&status=Submitted&page=1&pageSize=2")).ReadAsync<PagedResult<StaffClaimSummary>>();
        submitted.Items.Count.ShouldBe(2);
        submitted.PageSize.ShouldBe(2);
        submitted.Total.ShouldBeGreaterThanOrEqualTo(3);
        submitted.Items.ShouldAllBe(c => c.MarketCode == "MKT-E" && c.Status == ClaimStatus.Submitted);

        var byOfficer = await (await manager.GetAsync($"/api/claims?assignedOfficerId={SeedData.Users.OfficerE1}")).ReadAsync<PagedResult<StaffClaimSummary>>();
        byOfficer.Items.ShouldContain(c => c.Id == pickedUp);
        byOfficer.Items.ShouldAllBe(c => c.AssignedOfficer!.Id == SeedData.Users.OfficerE1);

        var capped = await (await manager.GetAsync("/api/claims?pageSize=500")).ReadAsync<PagedResult<StaffClaimSummary>>();
        capped.PageSize.ShouldBe(100);
    }

    [Theory]
    [InlineData("/api/claims?status=Lost")]
    [InlineData("/api/claims?market=MKT-Z")]
    [InlineData("/api/claims?page=0")]
    [InlineData("/api/officers?market=MKT-Z")]
    public async Task Bad_filters_return_400(string url)
    {
        using var manager = await Api.ClientForAsync(SeedData.Users.ManagerOne);

        (await manager.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Officers_lists_officers_filtered_by_market()
    {
        using var manager = await Api.ClientForAsync(SeedData.Users.ManagerOne);

        var all = await (await manager.GetAsync("/api/officers")).ReadAsync<List<UserSummary>>();
        var marketA = await (await manager.GetAsync("/api/officers?market=MKT-A")).ReadAsync<List<UserSummary>>();

        all.Count.ShouldBe(7);
        all.ShouldAllBe(u => u.Role == Role.Officer);
        marketA.Select(u => u.Id).ShouldBe([SeedData.Users.OfficerA1, SeedData.Users.OfficerA2], ignoreOrder: true);
    }

    [Theory]
    [InlineData("20000000-0000-0000-0000-000000000001")] // Claimant One
    [InlineData("20000000-0000-0000-0000-000000000011")] // Officer A1
    public async Task Non_managers_get_403(string userId)
    {
        using var client = await Api.ClientForAsync(Guid.Parse(userId));

        (await client.GetAsync("/api/claims")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await client.GetAsync("/api/officers")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
