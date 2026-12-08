using System.Net;
using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Reference;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace ClaimsPlatform.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class SubmitClaimTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Valid_claim_is_created_as_submitted()
    {
        using var client = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);

        var response = await client.SubmitAsync(TestApi.MotorClaim(marketCode: "MKT-C"));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var claim = await response.ReadAsync<ClaimantClaimView>();
        response.Headers.Location!.ToString().ShouldBe($"/api/claims/{claim.Id}");
        claim.Status.ShouldBe(ClaimStatus.Submitted);
        claim.Reference.ShouldMatch(@"^CLM-\d{6}$");
        claim.Currency.ShouldBe("GBP");
        claim.VehicleRegistration.ShouldBe("AB12 CDE");
        claim.History.ShouldHaveSingleItem().Action.ShouldBe(HistoryAction.Submitted);
    }

    [Fact]
    public async Task Same_key_and_same_body_returns_the_original_claim()
    {
        using var client = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        var key = Guid.NewGuid();
        var request = TestApi.MotorClaim(amount: 777m);

        var first = await (await client.SubmitAsync(request, key)).ReadAsync<ClaimantClaimView>();
        var repeat = await client.SubmitAsync(request, key);

        repeat.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await repeat.ReadAsync<ClaimantClaimView>()).Id.ShouldBe(first.Id);
        var mine = await (await client.GetAsync("/api/claims/mine")).ReadAsync<List<ClaimSummary>>();
        mine.Count(c => c.Reference == first.Reference).ShouldBe(1);
    }

    [Fact]
    public async Task Same_key_with_a_different_body_returns_409()
    {
        using var client = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        var key = Guid.NewGuid();
        await client.SubmitAsync(TestApi.MotorClaim(amount: 100m), key);

        var response = await client.SubmitAsync(TestApi.MotorClaim(amount: 200m), key);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.ReadAsync<ProblemDetails>()).Extensions["code"]!.ToString().ShouldBe("idempotency_key_reused");
    }

    [Fact]
    public async Task The_same_key_from_two_claimants_creates_two_claims()
    {
        using var one = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        using var two = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantTwo);
        var key = Guid.NewGuid();

        var first = await one.SubmitAsync(TestApi.MotorClaim(), key);
        var second = await two.SubmitAsync(TestApi.MotorClaim(), key);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Missing_idempotency_key_returns_400()
    {
        using var client = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);

        var response = await client.PostAsync("/api/claims",
            System.Net.Http.Json.JsonContent.Create(TestApi.MotorClaim(), options: TestApi.Json));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ReadAsync<ValidationProblemDetails>()).Errors.ShouldContainKey(ClaimEndpoints.IdempotencyKeyHeader);
    }

    [Fact]
    public async Task Invalid_claim_returns_400_with_field_errors()
    {
        using var client = await postgres.Api.ClientForAsync(SeedData.Users.ClaimantOne);
        var request = TestApi.MotorClaim() with
        {
            IncidentType = IncidentType.Fire,
            VehicleRegistration = null,
            IncidentDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5),
        };

        var response = await client.SubmitAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var errors = (await response.ReadAsync<ValidationProblemDetails>()).Errors;
        errors.Keys.ShouldBe(["IncidentType", "IncidentDate", "VehicleRegistration"], ignoreOrder: true);
    }

    [Fact]
    public async Task Officer_cannot_submit_a_claim()
    {
        using var client = await postgres.Api.ClientForAsync(SeedData.Users.OfficerA1);

        var response = await client.SubmitAsync(TestApi.MotorClaim());

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
