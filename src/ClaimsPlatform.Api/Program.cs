using System.Text.Json.Serialization;
using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Health;
using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Infrastructure;
using ClaimsPlatform.Api.Insights;
using ClaimsPlatform.Api.Outbox;
using ClaimsPlatform.Api.Reference;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSingleton(TimeProvider.System);

var connectionString = builder.Configuration.GetConnectionString("Claims")
    ?? throw new InvalidOperationException("Connection string 'Claims' is not configured.");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddDbContext<AppDbContext>((sp, o) => o.UseNpgsql(
    sp.GetRequiredService<NpgsqlDataSource>(),
    // Pin the history table's schema. Unqualified, Postgres resolves it through search_path ("$user", public),
    // and a database user named like one of our schemas would make EF look in a different table on the next start.
    npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

builder.Services.AddClaimsAuth(builder.Configuration);
// The publisher creates the Kafka topic on first use, so the API starts and accepts claims even if Kafka is down.
builder.Services.AddOutboxPublishing(builder.Configuration);
builder.Services.AddInsights(builder.Configuration);

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapHealthEndpoints();
app.MapReferenceDataEndpoints();
app.MapClaimEndpoints();
app.MapClaimActionEndpoints();
app.MapManagerEndpoints();
app.MapInsightsEndpoints();

if (app.Configuration.GetValue<bool>("DevAuth:Enabled"))
{
    app.MapDevAuthEndpoints();
}

app.Run();

// Exposed so integration tests can host the API with WebApplicationFactory.
public partial class Program;
