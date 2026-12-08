using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ClaimsPlatform.Api.IntegrationTests;

// Hosts the API in memory against the given database.
// The "Testing" environment keeps appsettings.Development.json (local Compose settings) out of the tests,
// so every setting the API needs is given here.
public sealed class ApiFactory(string connectionString, IReadOnlyDictionary<string, string?>? overrides = null)
    : WebApplicationFactory<Program>
{
    public const string TestSigningKey = "integration-test-signing-key-not-a-secret-0001";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Claims"] = connectionString,
            ["Auth:SigningKey"] = TestSigningKey,
            ["DevAuth:Enabled"] = "true",
            ["Database:MigrateOnStartup"] = "true",
            // Keep test output readable: only warnings and errors from the API.
            ["Logging:LogLevel:Default"] = "Warning",
        };
        foreach (var (key, value) in overrides ?? new Dictionary<string, string?>())
        {
            settings[key] = value;
        }

        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }
    }
}
