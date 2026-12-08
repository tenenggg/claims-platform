using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Api.Insights;

// Applies one claim event to the read tables. Each event carries the claim's state before and after the change,
// so the claim is taken out of its old bucket and put into its new one; no claims table is read.
//
// Every change is an atomic SQL upsert ("add this delta"), never read-then-write, so events applied at the same
// time (several consumers, or a redelivery overlapping the original) can't overwrite each other's counts.
// The event id is inserted first, in the same transaction: if it's already there, the event was applied and
// nothing else runs. Rows are always touched in the same order to avoid deadlocks between concurrent events.
public sealed class InsightsProjector(AppDbContext db, TimeProvider clock)
{
    // Returns false when the event was already applied.
    public async Task<bool> ApplyAsync(ClaimEvent e, CancellationToken ct)
    {
        var c = e.Claim;
        var workload = new SortedDictionary<(string Market, Guid Officer, string Status), int>();
        var exposure = new SortedDictionary<(string Market, string Line, string Status), (int Claims, decimal Reserve)>();

        if (c.PreviousStatus is { } previous && ClaimLifecycle.IsOpen(previous))
        {
            Add(workload, (c.MarketCode, c.PreviousOfficerId ?? OfficerWorkload.Unassigned, previous.ToString()), -1);
            Add(exposure, (c.MarketCode, c.Line.ToString(), previous.ToString()), (-1, -c.PreviousReserve));
        }
        if (ClaimLifecycle.IsOpen(c.Status))
        {
            Add(workload, (c.MarketCode, c.AssignedOfficerId ?? OfficerWorkload.Unassigned, c.Status.ToString()), 1);
            Add(exposure, (c.MarketCode, c.Line.ToString(), c.Status.ToString()), (1, c.CurrentReserve));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var firstTime = await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO insights.processed_events ("EventId", "ProcessedAt") VALUES ({e.EventId}, {clock.GetUtcNow()})
            ON CONFLICT ("EventId") DO NOTHING
            """, ct);
        if (firstTime == 0)
        {
            return false;
        }

        foreach (var ((market, officer, status), delta) in workload.Where(w => w.Value != 0))
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO insights.officer_workload ("MarketCode", "OfficerId", "Status", "OpenCount")
                VALUES ({market}, {officer}, {status}, {delta})
                ON CONFLICT ("MarketCode", "OfficerId", "Status")
                DO UPDATE SET "OpenCount" = officer_workload."OpenCount" + EXCLUDED."OpenCount"
                """, ct);
        }

        foreach (var ((market, line, status), (claims, reserve)) in exposure.Where(x => x.Value != (0, 0m)))
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO insights.market_exposure ("MarketCode", "Line", "Status", "Currency", "ClaimCount", "ReserveTotal")
                VALUES ({market}, {line}, {status}, {c.Currency}, {claims}, {reserve})
                ON CONFLICT ("MarketCode", "Line", "Status")
                DO UPDATE SET "ClaimCount" = market_exposure."ClaimCount" + EXCLUDED."ClaimCount",
                              "ReserveTotal" = market_exposure."ReserveTotal" + EXCLUDED."ReserveTotal"
                """, ct);
        }

        if (c.AssignedOfficerId is { } officerId && Performance(e) is { } p)
        {
            var date = DateOnly.FromDateTime(e.OccurredAt.UtcDateTime);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO insights.officer_daily_performance
                    ("OfficerId", "Date", "MarketCode", "ClosedCount", "ApprovedCount", "RejectedCount", "DecisionCount", "TotalDecisionSeconds")
                VALUES ({officerId}, {date}, {c.MarketCode}, {p.Closed}, {p.Approved}, {p.Rejected}, {p.Decisions}, {p.Seconds})
                ON CONFLICT ("OfficerId", "Date")
                DO UPDATE SET "ClosedCount" = officer_daily_performance."ClosedCount" + EXCLUDED."ClosedCount",
                              "ApprovedCount" = officer_daily_performance."ApprovedCount" + EXCLUDED."ApprovedCount",
                              "RejectedCount" = officer_daily_performance."RejectedCount" + EXCLUDED."RejectedCount",
                              "DecisionCount" = officer_daily_performance."DecisionCount" + EXCLUDED."DecisionCount",
                              "TotalDecisionSeconds" = officer_daily_performance."TotalDecisionSeconds" + EXCLUDED."TotalDecisionSeconds"
                """, ct);
        }

        await transaction.CommitAsync(ct);
        return true;
    }

    // What an event adds to the officer's day: approve and reject are decisions; reject and settle close the claim.
    private static (int Closed, int Approved, int Rejected, int Decisions, long Seconds)? Performance(ClaimEvent e)
    {
        var seconds = (long)Math.Max(0, ((e.Claim.DecidedAt ?? e.OccurredAt) - e.Claim.SubmittedAt).TotalSeconds);
        return e.EventType switch
        {
            ClaimEventTypes.ClaimApproved => (0, 1, 0, 1, seconds),
            ClaimEventTypes.ClaimRejected => (1, 0, 1, 1, seconds),
            ClaimEventTypes.ClaimSettled => (1, 0, 0, 0, 0L),
            _ => null,
        };
    }

    private static void Add<TKey>(SortedDictionary<TKey, int> deltas, TKey key, int delta) where TKey : notnull =>
        deltas[key] = deltas.GetValueOrDefault(key) + delta;

    private static void Add<TKey>(SortedDictionary<TKey, (int, decimal)> deltas, TKey key, (int Claims, decimal Reserve) delta) where TKey : notnull
    {
        var current = deltas.GetValueOrDefault(key);
        deltas[key] = (current.Item1 + delta.Claims, current.Item2 + delta.Reserve);
    }
}
