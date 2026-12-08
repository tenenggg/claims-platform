using System.Net;
using System.Net.Http.Json;
using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Reference;
using Shouldly;

namespace ClaimsPlatform.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class AuthTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Dev_users_lists_seeded_users_of_every_role()
    {
        using var client = postgres.Api.CreateClient();

        var users = await (await client.GetAsync("/api/auth/dev-users")).ReadAsync<List<UserSummary>>();

        users.Select(u => u.Role).Distinct().OrderBy(r => r).ShouldBe([Role.Claimant, Role.Officer, Role.Manager]);
        users.Single(u => u.Id == SeedData.Users.OfficerA1).MarketCode.ShouldBe("MKT-A");
    }

    [Fact]
    public async Task Dev_login_returns_a_token_for_a_seeded_user()
    {
        using var client = postgres.Api.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/dev-login", new { userId = SeedData.Users.ManagerOne });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.ReadAsync<DevLoginResponse>();
        body.Token.ShouldNotBeNullOrWhiteSpace();
        body.User.Role.ShouldBe(Role.Manager);
    }

    [Fact]
    public async Task Dev_login_returns_404_for_an_unknown_user_and_400_without_a_user_id()
    {
        using var client = postgres.Api.CreateClient();

        (await client.PostAsJsonAsync("/api/auth/dev-login", new { userId = Guid.NewGuid() })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.PostAsJsonAsync("/api/auth/dev-login", new { })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Dev_endpoints_return_404_when_dev_auth_is_off()
    {
        await using var api = new ApiFactory(postgres.ConnectionString, new Dictionary<string, string?> { ["DevAuth:Enabled"] = "false" });
        using var client = api.CreateClient();

        (await client.GetAsync("/api/auth/dev-users")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.PostAsJsonAsync("/api/auth/dev-login", new { userId = SeedData.Users.ManagerOne })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Claim_endpoints_return_401_without_a_token()
    {
        using var client = postgres.Api.CreateClient();

        var response = await client.GetAsync("/api/claims/mine");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
