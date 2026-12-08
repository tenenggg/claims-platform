using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using Shouldly;

namespace ClaimsPlatform.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class HealthTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Health_returns_ok_when_the_database_is_reachable()
    {
        using var client = postgres.Api.CreateClient();

        var response = await client.GetAsync("/api/health");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<HealthBody>();
        body!.Status.ShouldBe("ok");
    }

    [Fact]
    public async Task Health_returns_503_when_the_database_is_unreachable()
    {
        var closedPort = GetUnusedPort();
        var connectionString = $"Host=127.0.0.1;Port={closedPort};Database=claims;Username=claims;Password=claims;Timeout=1";
        await using var factory = new ApiFactory(connectionString, new Dictionary<string, string?>
        {
            ["Database:MigrateOnStartup"] = "false",
        });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/health");

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        var body = await response.Content.ReadFromJsonAsync<HealthBody>();
        body!.Status.ShouldBe("unavailable");
    }

    [Fact]
    public async Task Api_restarts_against_an_already_migrated_database()
    {
        // The shared API has already migrated this database; a second start must find the history and do nothing.
        await using var restarted = new ApiFactory(postgres.ConnectionString);
        using var client = restarted.CreateClient();

        (await client.GetAsync("/api/health")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Unknown_route_returns_404_problem_details()
    {
        using var client = postgres.Api.CreateClient();

        var response = await client.GetAsync("/api/does-not-exist");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    private static int GetUnusedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private sealed record HealthBody(string Status);
}
