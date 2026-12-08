using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Infrastructure;
using ClaimsPlatform.Api.Reference;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Api.Claims;

// The contract's Page<T> shape: { items, page, pageSize, total }.
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

public static class ManagerEndpoints
{
    public const int MaxPageSize = 100;

    public static IEndpointRouteBuilder MapManagerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/claims", SearchAsync).WithTags("Claims").RequireAuthorization(Policies.Manager);
        app.MapGet("/api/officers", OfficersAsync).WithTags("Officers").RequireAuthorization(Policies.Manager);
        return app;
    }

    private static async Task<IResult> SearchAsync(
        string? market, string? status, string? line, Guid? assignedOfficerId, int? page, int? pageSize,
        AppDbContext db, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        ClaimStatus? statusFilter = null;
        ClaimLine? lineFilter = null;
        if (status is not null)
        {
            if (Enum.TryParse<ClaimStatus>(status, ignoreCase: true, out var s) && Enum.IsDefined(s)) statusFilter = s;
            else errors["status"] = ["Unknown status."];
        }
        if (line is not null)
        {
            if (Enum.TryParse<ClaimLine>(line, ignoreCase: true, out var l) && Enum.IsDefined(l)) lineFilter = l;
            else errors["line"] = ["Unknown line."];
        }
        var marketId = await MarketIdAsync(db, market, errors, ct);
        if (page < 1) errors["page"] = ["page must be 1 or more."];
        if (pageSize < 1) errors["pageSize"] = ["pageSize must be 1 or more."];
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var pageNumber = page ?? 1;
        var size = Math.Min(pageSize ?? 20, MaxPageSize);

        var query = db.Claims.AsNoTracking();
        if (marketId is not null) query = query.Where(c => c.MarketId == marketId);
        if (statusFilter is not null) query = query.Where(c => c.Status == statusFilter);
        if (lineFilter is not null) query = query.Where(c => c.Line == lineFilter);
        if (assignedOfficerId is not null) query = query.Where(c => c.AssignedOfficerId == assignedOfficerId);

        var total = await query.CountAsync(ct);
        // Worked out in 64 bits: (page - 1) * size can overflow an int and wrap to the wrong offset.
        var offset = (long)(pageNumber - 1) * size;
        var items = offset >= total
            ? []
            : await query
                .Include(c => c.Market).Include(c => c.AssignedOfficer).ThenInclude(u => u!.Market)
                .OrderByDescending(c => c.SubmittedAt).ThenByDescending(c => c.Number)
                .Skip((int)offset).Take(size)
                .ToListAsync(ct);

        return Results.Ok(new PagedResult<StaffClaimSummary>(items.Select(ClaimViews.StaffSummary).ToList(), pageNumber, size, total));
    }

    private static async Task<IResult> OfficersAsync(string? market, AppDbContext db, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        var marketId = await MarketIdAsync(db, market, errors, ct);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var officers = await db.Users.AsNoTracking().Include(u => u.Market)
            .Where(u => u.Role == Role.Officer && (marketId == null || u.MarketId == marketId))
            .OrderBy(u => u.DisplayName)
            .ToListAsync(ct);
        return Results.Ok(officers.Select(UserSummary.From));
    }

    private static async Task<Guid?> MarketIdAsync(AppDbContext db, string? code, Dictionary<string, string[]> errors, CancellationToken ct)
    {
        if (code is null)
        {
            return null;
        }

        var id = await db.Markets.Where(m => m.Code == code).Select(m => (Guid?)m.Id).SingleOrDefaultAsync(ct);
        if (id is null)
        {
            errors["market"] = ["Unknown market."];
        }
        return id;
    }
}
