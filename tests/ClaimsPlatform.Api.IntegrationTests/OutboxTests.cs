using System.Net;
using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Reference;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace ClaimsPlatform.Api.IntegrationTests;

// The outbox is written in the same transaction as the claim. These tests need only Postgres.
[Collection(ApiCollection.Name)]
public sealed class OutboxTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Each_successful_action_writes_its_event_in_order()
    {
        using var claimant = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await postgres.Api.ClientForAsync(SeedData.Users.OfficerA1);
        var id = await ClaimActionTests.SubmitAndPickUpAsync(claimant, officer, "MKT-A");
        await officer.PostJsonAsync($"/api/claims/{id}/approve", new { approvedAmount = 100m });

        var types = await EventTypesAsync(id);

        types.ShouldBe([ClaimEventTypes.ClaimSubmitted, ClaimEventTypes.ClaimAssigned, ClaimEventTypes.ClaimApproved]);
        await using var db = postgres.NewDbContext();
        var submitted = await db.OutboxMessages.SingleAsync(m => m.Key == id.ToString() && m.Type == ClaimEventTypes.ClaimSubmitted);
        submitted.PublishedAt.ShouldBeNull();
        using var payload = System.Text.Json.JsonDocument.Parse(submitted.Payload);
        payload.RootElement.GetProperty("claim").GetProperty("reference").GetString().ShouldStartWith("CLM-");
        payload.RootElement.GetProperty("eventId").GetGuid().ShouldBe(submitted.Id);
    }

    [Fact]
    public async Task A_rejected_action_writes_no_event()
    {
        using var claimant = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await postgres.Api.ClientForAsync(SeedData.Users.OfficerA1);
        var id = await ClaimActionTests.SubmitAndPickUpAsync(claimant, officer, "MKT-A");

        (await officer.PostAsync($"/api/claims/{id}/settle", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await officer.PostJsonAsync($"/api/claims/{id}/approve", new { approvedAmount = 999999m })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await EventTypesAsync(id)).ShouldBe([ClaimEventTypes.ClaimSubmitted, ClaimEventTypes.ClaimAssigned]);
    }

    [Fact]
    public async Task The_loser_of_a_race_writes_no_event()
    {
        using var claimant = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var a1 = await postgres.Api.ClientForAsync(SeedData.Users.OfficerA1);
        using var a2 = await postgres.Api.ClientForAsync(SeedData.Users.OfficerA2);
        var claim = await (await claimant.SubmitAsync(TestApi.MotorClaim("MKT-A"))).ReadAsync<ClaimantClaimView>();

        await Task.WhenAll(a1.PostAsync($"/api/claims/{claim.Id}/pick-up", null), a2.PostAsync($"/api/claims/{claim.Id}/pick-up", null));

        (await EventTypesAsync(claim.Id)).Count(t => t == ClaimEventTypes.ClaimAssigned).ShouldBe(1);
    }

    [Fact]
    public async Task Events_carry_no_free_text()
    {
        using var claimant = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await postgres.Api.ClientForAsync(SeedData.Users.OfficerA1);
        var claim = await (await claimant.SubmitAsync(TestApi.MotorClaim("MKT-A") with { Description = "PRIVATE-DESCRIPTION" })).ReadAsync<ClaimantClaimView>();
        await officer.PostAsync($"/api/claims/{claim.Id}/pick-up", null);
        await officer.PostJsonAsync($"/api/claims/{claim.Id}/info-requests", new { message = "PRIVATE-REQUEST" });
        await claimant.PostJsonAsync($"/api/claims/{claim.Id}/info-responses", new { message = "PRIVATE-REPLY" });
        await officer.PostJsonAsync($"/api/claims/{claim.Id}/reject", new { reasonCode = "NotCovered", note = "PRIVATE-NOTE" });

        await using var db = postgres.NewDbContext();
        var payloads = await db.OutboxMessages.Where(m => m.Key == claim.Id.ToString()).Select(m => m.Payload).ToListAsync();

        payloads.Count.ShouldBe(5);
        payloads.ShouldAllBe(p => !p.Contains("PRIVATE-"));
    }

    private async Task<List<string>> EventTypesAsync(Guid claimId)
    {
        await using var db = postgres.NewDbContext();
        return await db.OutboxMessages.Where(m => m.Key == claimId.ToString())
            .OrderBy(m => m.OccurredAt).ThenBy(m => m.Id).Select(m => m.Type).ToListAsync();
    }
}
