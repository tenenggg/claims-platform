using System.Security.Claims;
using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Infrastructure;
using ClaimsPlatform.Api.Reference;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Api.Insights;

public sealed record OfficerWorkloadView(UserSummary Officer, IReadOnlyDictionary<ClaimStatus, int> OpenByStatus);

public sealed record MarketWorkloadView(string MarketCode, int UnassignedCount, IReadOnlyList<OfficerWorkloadView> Officers);

public sealed record OfficerPerformanceView(
    UserSummary Officer, string MarketCode, int ClosedCount, int ApprovedCount, int RejectedCount, decimal? AvgDaysToDecision);

public sealed record ExposureRow(string MarketCode, string Currency, ClaimLine Line, ClaimStatus Status, int ClaimCount, decimal ReserveTotal);

public sealed record CurrencyTotal(string Currency, decimal ReserveTotal);

public sealed record ExposureView(IReadOnlyList<ExposureRow> Items, IReadOnlyList<CurrencyTotal> TotalsByCurrency);

// Dashboards read only the insights tables (plus users and markets for names), never the claims tables.
// The data comes through Kafka, so it can lag a few seconds behind the claim endpoints.
public static class InsightsEndpoints
{
    public const int DefaultPeriodDays = 30;

    public static IEndpointRouteBuilder MapInsightsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/insights").WithTags("Insights");
        group.MapGet("/workload", WorkloadAsync).RequireAuthorization(p => p.RequireRole(nameof(Role.Officer), nameof(Role.Manager)));
        group.MapGet("/performance", PerformanceAsync).RequireAuthorization(p => p.RequireRole(nameof(Role.Officer), nameof(Role.Manager)));
        group.MapGet("/exposure", ExposureAsync).RequireAuthorization(Policies.Manager);
        return app;
    }

    private static async Task<IResult> WorkloadAsync(string? market, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
    {
        var scope = await MarketScopeAsync(market, principal, db, ct);
        if (scope.Error is not null)
        {
            return scope.Error;
        }

        var markets = scope.Markets;
        var codes = markets.Select(m => m.Code).ToList();
        var rows = await db.OfficerWorkloads.AsNoTracking()
            .Where(w => codes.Contains(w.MarketCode) && w.OpenCount > 0)
            .ToListAsync(ct);
        var officers = await OfficersAsync(db, markets, ct);

        var view = markets.Select(m => new MarketWorkloadView(
            m.Code,
            rows.Where(r => r.MarketCode == m.Code && r.OfficerId == OfficerWorkload.Unassigned).Sum(r => r.OpenCount),
            officers.Where(o => o.MarketId == m.Id)
                .Select(o => new OfficerWorkloadView(
                    UserSummary.From(o),
                    rows.Where(r => r.OfficerId == o.Id).ToDictionary(r => r.Status, r => r.OpenCount)))
                .ToList()));
        return Results.Ok(view);
    }

    private static async Task<IResult> PerformanceAsync(
        string? market, DateOnly? from, DateOnly? to, ClaimsPrincipal principal, AppDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var end = to ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var start = from ?? end.AddDays(-(DefaultPeriodDays - 1));
        if (start > end)
        {
            return ApiResults.Validation("from", "from must be on or before to.");
        }

        var scope = await MarketScopeAsync(market, principal, db, ct);
        if (scope.Error is not null)
        {
            return scope.Error;
        }

        var officers = await OfficersAsync(db, scope.Markets, ct);
        var officerIds = officers.Select(o => o.Id).ToList();
        var totals = await db.OfficerDailyPerformance.AsNoTracking()
            .Where(p => officerIds.Contains(p.OfficerId) && p.Date >= start && p.Date <= end)
            .GroupBy(p => p.OfficerId)
            .Select(g => new
            {
                OfficerId = g.Key,
                Closed = g.Sum(p => p.ClosedCount),
                Approved = g.Sum(p => p.ApprovedCount),
                Rejected = g.Sum(p => p.RejectedCount),
                Decisions = g.Sum(p => p.DecisionCount),
                Seconds = g.Sum(p => p.TotalDecisionSeconds),
            })
            .ToDictionaryAsync(t => t.OfficerId, ct);

        var view = officers.Select(o =>
        {
            totals.TryGetValue(o.Id, out var t);
            decimal? avgDays = t is null || t.Decisions == 0
                ? null
                : Math.Round((decimal)t.Seconds / t.Decisions / 86_400m, 2);
            return new OfficerPerformanceView(UserSummary.From(o), o.Market!.Code, t?.Closed ?? 0, t?.Approved ?? 0, t?.Rejected ?? 0, avgDays);
        });
        return Results.Ok(view);
    }

    private static async Task<IResult> ExposureAsync(string? market, string? line, AppDbContext db, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        ClaimLine? lineFilter = null;
        if (line is not null)
        {
            if (Enum.TryParse<ClaimLine>(line, ignoreCase: true, out var l) && Enum.IsDefined(l)) lineFilter = l;
            else errors["line"] = ["Unknown line."];
        }
        var codes = await db.Markets.Select(m => m.Code).ToListAsync(ct);
        if (market is not null && !codes.Contains(market))
        {
            errors["market"] = ["Unknown market."];
        }
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var query = db.MarketExposures.AsNoTracking().Where(x => x.ClaimCount > 0 && codes.Contains(x.MarketCode));
        if (market is not null) query = query.Where(x => x.MarketCode == market);
        if (lineFilter is not null) query = query.Where(x => x.Line == lineFilter);
        var rows = (await query.ToListAsync(ct))
            .OrderBy(x => x.MarketCode).ThenBy(x => x.Line).ThenBy(x => x.Status)
            .Select(x => new ExposureRow(x.MarketCode, x.Currency, x.Line, x.Status, x.ClaimCount, x.ReserveTotal))
            .ToList();

        // No FX conversion (M2): totals stay per currency.
        var totals = rows.GroupBy(r => r.Currency).OrderBy(g => g.Key)
            .Select(g => new CurrencyTotal(g.Key, g.Sum(r => r.ReserveTotal)))
            .ToList();
        return Results.Ok(new ExposureView(rows, totals));
    }

    // Managers see any market (all of them by default). Officers see only their own: it's the default,
    // and asking for another market is a 403.
    private static async Task<(List<Market> Markets, IResult? Error)> MarketScopeAsync(
        string? code, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
    {
        var user = CurrentUser.From(principal);
        var all = await db.Markets.AsNoTracking().OrderBy(m => m.Code).ToListAsync(ct);
        var requested = code is null ? null : all.SingleOrDefault(m => m.Code == code);
        if (code is not null && requested is null)
        {
            return ([], ApiResults.Validation("market", "Unknown market."));
        }

        if (user.Role == Role.Manager)
        {
            return (requested is null ? all : [requested], null);
        }

        var own = all.Single(m => m.Id == user.MarketId);
        if (requested is not null && requested.Id != own.Id)
        {
            return ([], ApiResults.Forbidden("Officers can only see insights for their own market."));
        }
        return ([own], null);
    }

    private static Task<List<User>> OfficersAsync(AppDbContext db, List<Market> markets, CancellationToken ct)
    {
        var ids = markets.Select(m => m.Id).ToList();
        return db.Users.AsNoTracking().Include(u => u.Market)
            .Where(u => u.Role == Role.Officer && u.MarketId != null && ids.Contains(u.MarketId.Value))
            .OrderBy(u => u.DisplayName)
            .ToListAsync(ct);
    }
}
