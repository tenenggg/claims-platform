using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ClaimsPlatform.Api.IntegrationTests;

// Hosts the API in memory against the given database.
// The "Testing" environment keeps appsettings.Development.json (local Compose settings) out of the tests.
public sealed class ApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Claims", connectionString);
    }
}
