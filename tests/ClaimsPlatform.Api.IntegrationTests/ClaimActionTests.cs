using System.Net;
using System.Text.Json;
using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Reference;
using Shouldly;

namespace ClaimsPlatform.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class ClaimActionTests(PostgresFixture postgres)
{
    private ApiFactory Api => postgres.Api;

    [Fact]
    public async Task Full_journey_from_submission_to_settlement()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await Api.ClientForAsync(SeedData.Users.OfficerC1);
        var id = await SubmitAndPickUpAsync(claimant, officer, "MKT-C", amount: 2000m);

        (await officer.PostJsonAsync($"/api/claims/{id}/info-requests", new { message = "Please send the repair quote." })).StatusCode.ShouldBe(HttpStatusCode.OK);
        var reply = await claimant.PostJsonAsync($"/api/claims/{id}/info-responses", new { message = "Quote attached: 1,800." });
        reply.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await reply.ReadAsync<ClaimantClaimView>()).Status.ShouldBe(ClaimStatus.UnderReview);
        (await officer.PostJsonAsync($"/api/claims/{id}/reserve", new { amount = 1800m, reason = "Repair quote" })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await officer.PostJsonAsync($"/api/claims/{id}/approve", new { approvedAmount = 1750m, note = "Agreed with garage." })).StatusCode.ShouldBe(HttpStatusCode.OK);
        var settled = await officer.PostAsync($"/api/claims/{id}/settle", null);

        settled.StatusCode.ShouldBe(HttpStatusCode.OK);
        var view = await settled.ReadAsync<StaffClaimView>();
        view.Status.ShouldBe(ClaimStatus.Settled);
        view.ApprovedAmount.ShouldBe(1750m);
        view.CurrentReserve.ShouldBe(0m);
        view.SettledAt.ShouldNotBeNull();
        view.History.Select(h => h.Action).ShouldBe([
            HistoryAction.Submitted, HistoryAction.PickedUp, HistoryAction.InfoRequested, HistoryAction.InfoProvided,
            HistoryAction.ReserveChanged, HistoryAction.Approved, HistoryAction.Settled]);
        view.History.Single(h => h.Action == HistoryAction.Approved).Note.ShouldBe("Agreed with garage.");
        view.ReserveChanges.Select(r => (r.OldAmount, r.NewAmount)).ShouldBe([(2000m, 1800m), (1800m, 1750m), (1750m, 0m)]);
    }

    [Fact]
    public async Task Claim_can_be_rejected_while_waiting_for_info()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await Api.ClientForAsync(SeedData.Users.OfficerC1);
        var id = await SubmitAndPickUpAsync(claimant, officer, "MKT-C");
        await officer.PostJsonAsync($"/api/claims/{id}/info-requests", new { message = "Please send photos." });

        var response = await officer.PostJsonAsync($"/api/claims/{id}/reject", new { reasonCode = "InsufficientEvidence", note = "No reply received." });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var view = await response.ReadAsync<StaffClaimView>();
        view.Status.ShouldBe(ClaimStatus.Rejected);
        view.CurrentReserve.ShouldBe(0m);
        view.Rejection!.Note.ShouldBe("No reply received.");
    }

    [Fact]
    public async Task Claimant_view_hides_internal_details()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await Api.ClientForAsync(SeedData.Users.OfficerA1);
        using var manager = await Api.ClientForAsync(SeedData.Users.ManagerOne);
        var id = await SubmitAndPickUpAsync(claimant, officer, "MKT-A");
        await officer.PostJsonAsync($"/api/claims/{id}/reserve", new { amount = 100m, reason = "Initial estimate" });
        await manager.PostJsonAsync($"/api/claims/{id}/assign", new { officerId = SeedData.Users.OfficerA2 });
        using var officerA2 = await Api.ClientForAsync(SeedData.Users.OfficerA2);
        await officerA2.PostJsonAsync($"/api/claims/{id}/reject", new { reasonCode = "NotCovered", note = "Internal: excluded under section 4." });

        var json = await (await claimant.GetAsync($"/api/claims/{id}")).Content.ReadAsStringAsync();

        using var doc = JsonDocument.Parse(json);
        doc.RootElement.TryGetProperty("reserveChanges", out _).ShouldBeFalse();
        doc.RootElement.TryGetProperty("currentReserve", out _).ShouldBeFalse();
        doc.RootElement.GetProperty("rejection").TryGetProperty("note", out _).ShouldBeFalse();
        var actions = doc.RootElement.GetProperty("history").EnumerateArray().Select(h => h.GetProperty("action").GetString()).ToList();
        actions.ShouldBe(["submitted", "picked_up", "rejected"]);
        json.ShouldNotContain("Internal: excluded");
    }

    [Fact]
    public async Task Officer_actions_need_the_assigned_officer()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var assigned = await Api.ClientForAsync(SeedData.Users.OfficerA1);
        using var colleague = await Api.ClientForAsync(SeedData.Users.OfficerA2);
        using var otherMarket = await Api.ClientForAsync(SeedData.Users.OfficerB1);
        var id = await SubmitAndPickUpAsync(claimant, assigned, "MKT-A");

        (await colleague.PostJsonAsync($"/api/claims/{id}/approve", new { approvedAmount = 10m })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await otherMarket.PostJsonAsync($"/api/claims/{id}/approve", new { approvedAmount = 10m })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await claimant.PostJsonAsync($"/api/claims/{id}/approve", new { approvedAmount = 10m })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Only_the_owning_claimant_can_reply_to_an_info_request()
    {
        using var owner = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var other = await Api.ClientForAsync(SeedData.Users.ClaimantTwo);
        using var officer = await Api.ClientForAsync(SeedData.Users.OfficerA1);
        var id = await SubmitAndPickUpAsync(owner, officer, "MKT-A");
        await officer.PostJsonAsync($"/api/claims/{id}/info-requests", new { message = "Please send photos." });

        (await other.PostJsonAsync($"/api/claims/{id}/info-responses", new { message = "Not mine." })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await officer.PostJsonAsync($"/api/claims/{id}/info-responses", new { message = "Not a claimant." })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("approve", """{"approvedAmount":5000.00}""", "approvedAmount")]   // more than claimed (1250.50)
    [InlineData("approve", """{"approvedAmount":0}""", "approvedAmount")]
    [InlineData("approve", """{"approvedAmount":10.555}""", "approvedAmount")]
    [InlineData("reject", """{"note":"Missing reason"}""", "reasonCode")]
    [InlineData("reject", """{"reasonCode":"NotCovered"}""", "note")]
    [InlineData("info-requests", """{"message":"  "}""", "message")]
    [InlineData("reserve", """{"amount":-1,"reason":"Negative"}""", "amount")]
    [InlineData("reserve", """{"amount":1250.50,"reason":"Same amount"}""", "amount")]
    [InlineData("reserve", """{"amount":100}""", "reason")]
    public async Task Invalid_requests_return_400_on_the_field(string action, string body, string field)
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await Api.ClientForAsync(SeedData.Users.OfficerA1);
        var id = await SubmitAndPickUpAsync(claimant, officer, "MKT-A");

        var response = await officer.PostAsync($"/api/claims/{id}/{action}",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ErrorFieldsAsync()).ShouldContain(field);
    }

    [Fact]
    public async Task Unknown_rejection_reason_returns_400()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await Api.ClientForAsync(SeedData.Users.OfficerA1);
        var id = await SubmitAndPickUpAsync(claimant, officer, "MKT-A");

        var response = await officer.PostAsync($"/api/claims/{id}/reject",
            new StringContent("""{"reasonCode":"BadLuck","note":"x"}""", System.Text.Encoding.UTF8, "application/json"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Actions_from_the_wrong_status_return_409_invalid_transition()
    {
        using var claimant = await Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await Api.ClientForAsync(SeedData.Users.OfficerA1);
        var id = await SubmitAndPickUpAsync(claimant, officer, "MKT-A");

        var settle = await officer.PostAsync($"/api/claims/{id}/settle", null);
        var reply = await claimant.PostJsonAsync($"/api/claims/{id}/info-responses", new { message = "Nobody asked." });
        await officer.PostJsonAsync($"/api/claims/{id}/info-requests", new { message = "Please send photos." });
        var approve = await officer.PostJsonAsync($"/api/claims/{id}/approve", new { approvedAmount = 10m });

        foreach (var response in new[] { settle, reply, approve })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await response.ErrorCodeAsync()).ShouldBe("invalid_transition");
        }
    }

    public static async Task<Guid> SubmitAndPickUpAsync(HttpClient claimant, HttpClient officer, string market, decimal amount = 1250.50m)
    {
        var claim = await (await claimant.SubmitAsync(TestApi.MotorClaim(market, amount))).ReadAsync<ClaimantClaimView>();
        (await officer.PostAsync($"/api/claims/{claim.Id}/pick-up", null)).EnsureSuccessStatusCode();
        return claim.Id;
    }
}
