using System.Net;
using System.Text.Json;
using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Reference;
using Shouldly;

namespace ClaimsPlatform.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class ReadClaimTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Mine_lists_only_the_callers_claims_newest_first()
    {
        using var one = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var two = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantTwo);
        var older = await (await one.SubmitAsync(TestApi.MotorClaim())).ReadAsync<ClaimantClaimView>();
        var newer = await (await one.SubmitAsync(TestApi.MotorClaim())).ReadAsync<ClaimantClaimView>();
        var someoneElses = await (await two.SubmitAsync(TestApi.MotorClaim())).ReadAsync<ClaimantClaimView>();

        var mine = await (await one.GetAsync("/api/claims/mine")).ReadAsync<List<ClaimSummary>>();

        mine.ShouldNotContain(c => c.Id == someoneElses.Id);
        var ids = mine.Select(c => c.Id).ToList();
        ids.IndexOf(newer.Id).ShouldBeLessThan(ids.IndexOf(older.Id));
    }

    [Fact]
    public async Task Owner_sees_the_claimant_view_without_reserve()
    {
        using var owner = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        var claim = await (await owner.SubmitAsync(TestApi.MotorClaim())).ReadAsync<ClaimantClaimView>();

        var response = await owner.GetAsync($"/api/claims/{claim.Id}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.TryGetProperty("currentReserve", out _).ShouldBeFalse();
        json.RootElement.GetProperty("reference").GetString().ShouldBe(claim.Reference);
    }

    [Fact]
    public async Task Another_claimant_gets_404()
    {
        using var owner = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var other = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantTwo);
        var claim = await (await owner.SubmitAsync(TestApi.MotorClaim())).ReadAsync<ClaimantClaimView>();

        (await other.GetAsync($"/api/claims/{claim.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Officer_in_the_claims_market_sees_the_staff_view()
    {
        using var owner = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await postgres.Api.ClientForAsync(SeedData.Users.OfficerA1);
        var claim = await (await owner.SubmitAsync(TestApi.MotorClaim("MKT-A", amount: 900m))).ReadAsync<ClaimantClaimView>();

        var response = await officer.GetAsync($"/api/claims/{claim.Id}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var view = await response.ReadAsync<StaffClaimView>();
        view.CurrentReserve.ShouldBe(900m);
        view.Claimant.Id.ShouldBe(SeedData.Users.ClaimantOne);
    }

    [Fact]
    public async Task Officer_in_another_market_gets_404()
    {
        using var owner = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var officer = await postgres.Api.ClientForAsync(SeedData.Users.OfficerB1);
        var claim = await (await owner.SubmitAsync(TestApi.MotorClaim("MKT-A"))).ReadAsync<ClaimantClaimView>();

        (await officer.GetAsync($"/api/claims/{claim.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Manager_sees_any_claim()
    {
        using var owner = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var manager = await postgres.Api.ClientForAsync(SeedData.Users.ManagerOne);
        var claim = await (await owner.SubmitAsync(TestApi.MotorClaim("MKT-E"))).ReadAsync<ClaimantClaimView>();

        var response = await manager.GetAsync($"/api/claims/{claim.Id}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.ReadAsync<StaffClaimView>()).MarketCode.ShouldBe("MKT-E");
    }

    [Fact]
    public async Task Non_uuid_id_returns_404()
    {
        using var manager = await postgres.Api.ClientForAsync(SeedData.Users.ManagerOne);

        (await manager.GetAsync("/api/claims/not-a-uuid")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Reference_data_lists_markets_incident_types_and_rejection_reasons()
    {
        using var client = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);

        var data = await (await client.GetAsync("/api/reference-data")).ReadAsync<ReferenceDataResponse>();

        data.Markets.Count.ShouldBe(6);
        data.IncidentTypes[ClaimLine.Motor].ShouldContain(IncidentType.Glass);
        data.IncidentTypes[ClaimLine.Property].ShouldNotContain(IncidentType.Glass);
        data.RejectionReasons.Count.ShouldBe(5);
    }
}
