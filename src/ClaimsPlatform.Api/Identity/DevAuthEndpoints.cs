using ClaimsPlatform.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Api.Identity;

public sealed record UserSummary(Guid Id, string DisplayName, Role Role, string? MarketCode)
{
    public static UserSummary From(User user) => new(user.Id, user.DisplayName, user.Role, user.Market?.Code);
}

public sealed record DevLoginRequest(Guid? UserId);

public sealed record DevLoginResponse(string Token, UserSummary User);

// Local-only sign-in: pick a seeded user and get a token. Mapped only when DevAuth:Enabled is true,
// so the endpoints return 404 everywhere else.
public static class DevAuthEndpoints
{
    public static IEndpointRouteBuilder MapDevAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth").AllowAnonymous();

        group.MapGet("/dev-users", async (AppDbContext db, CancellationToken ct) =>
        {
            var users = await db.Users.AsNoTracking().Include(u => u.Market)
                .OrderBy(u => u.Role).ThenBy(u => u.DisplayName)
                .ToListAsync(ct);
            return Results.Ok(users.Select(UserSummary.From));
        });

        group.MapPost("/dev-login", async (DevLoginRequest request, AppDbContext db, TokenIssuer tokens, CancellationToken ct) =>
        {
            if (request.UserId is not { } userId)
            {
                return ApiResults.Validation("userId", "userId is required.");
            }

            var user = await db.Users.AsNoTracking().Include(u => u.Market).SingleOrDefaultAsync(u => u.Id == userId, ct);
            if (user is null)
            {
                return ApiResults.NotFound("No user with this id.");
            }

            return Results.Ok(new DevLoginResponse(tokens.Issue(user), UserSummary.From(user)));
        });

        return app;
    }
}
