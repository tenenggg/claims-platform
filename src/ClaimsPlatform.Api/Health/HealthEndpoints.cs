using Npgsql;

namespace ClaimsPlatform.Api.Health;

public static class HealthEndpoints
{
    private static readonly TimeSpan DatabaseTimeout = TimeSpan.FromSeconds(2);

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/health", CheckAsync)
            .WithName("GetHealth")
            .WithTags("Health")
            .AllowAnonymous();

        return app;
    }

    // Reports whether the API can reach its database: 200 when it can, 503 when it can't.
    private static async Task<IResult> CheckAsync(
        NpgsqlDataSource dataSource,
        ILoggerFactory loggerFactory,
        CancellationToken requestAborted)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);
        timeout.CancelAfter(DatabaseTimeout);

        try
        {
            await using var command = dataSource.CreateCommand("SELECT 1");
            await command.ExecuteScalarAsync(timeout.Token);
            return Results.Ok(new HealthResponse("ok"));
        }
        catch (Exception ex) when (ex is NpgsqlException or OperationCanceledException or TimeoutException)
        {
            loggerFactory.CreateLogger(typeof(HealthEndpoints))
                .LogWarning(ex, "Health check could not reach the database");
            return Results.Json(new HealthResponse("unavailable"), statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    public sealed record HealthResponse(string Status);
}
