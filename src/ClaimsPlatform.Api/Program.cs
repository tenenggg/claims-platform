using ClaimsPlatform.Api.Health;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var connectionString = builder.Configuration.GetConnectionString("Claims")
    ?? throw new InvalidOperationException("Connection string 'Claims' is not configured.");
builder.Services.AddNpgsqlDataSource(connectionString);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapHealthEndpoints();

app.Run();

// Exposed so integration tests can host the API with WebApplicationFactory.
public partial class Program;
