using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ClaimsPlatform.Api.Insights;

// Applies one claim event to the read tables. Each event carries the claim's state before and after the change,
// so the claim is taken out of its old bucket and put into its new one; no claims table is read.
public sealed class InsightsProjector(AppDbContext db, TimeProvider clock)
{
    // Returns false when the event was already applied.
    public async Task<bool> ApplyAsync(ClaimEvent e, CancellationToken ct)
    {
        if (await db.ProcessedEvents.AnyAsync(p => p.EventId == e.EventId, ct))
        {
            return false;
        }

        var c = e.Claim;
        if (c.PreviousStatus is { } previous && ClaimLifecycle.IsOpen(previous))
        {
            (await WorkloadAsync(c.MarketCode, c.PreviousOfficerId, previous, ct)).Add(-1);
            (await ExposureAsync(c, previous, ct)).Add(-1, -c.PreviousReserve);
        }
        if (ClaimLifecycle.IsOpen(c.Status))
        {
            (await WorkloadAsync(c.MarketCode, c.AssignedOfficerId, c.Status, ct)).Add(1);
            (await ExposureAsync(c, c.Status, ct)).Add(1, c.CurrentReserve);
        }

        if (c.AssignedOfficerId is { } officerId)
        {
            switch (e.EventType)
            {
                case ClaimEventTypes.ClaimApproved:
                case ClaimEventTypes.ClaimRejected:
                    var performance = await PerformanceAsync(officerId, e, ct);
                    performance.RecordDecision(e.EventType == ClaimEventTypes.ClaimApproved, (c.DecidedAt ?? e.OccurredAt) - c.SubmittedAt);
                    if (e.EventType == ClaimEventTypes.ClaimRejected)
                    {
                        performance.RecordClosed();
                    }
                    break;
                case ClaimEventTypes.ClaimSettled:
                    (await PerformanceAsync(officerId, e, ct)).RecordClosed();
                    break;
            }
        }

        db.ProcessedEvents.Add(new ProcessedEvent(e.EventId, clock.GetUtcNow()));
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Applied by someone else in the meantime.
            db.ChangeTracker.Clear();
            return false;
        }
    }

    // FindAsync looks in the change tracker first, so a bucket touched twice by one event is the same row.
    private async Task<OfficerWorkload> WorkloadAsync(string market, Guid? officerId, ClaimStatus status, CancellationToken ct)
    {
        var officer = officerId ?? OfficerWorkload.Unassigned;
        var row = await db.OfficerWorkloads.FindAsync([market, officer, status], ct);
        if (row is null)
        {
            row = new OfficerWorkload(market, officer, status);
            db.OfficerWorkloads.Add(row);
        }
        return row;
    }

    private async Task<MarketExposure> ExposureAsync(ClaimSnapshot c, ClaimStatus status, CancellationToken ct)
    {
        var row = await db.MarketExposures.FindAsync([c.MarketCode, c.Line, status], ct);
        if (row is null)
        {
            row = new MarketExposure(c.MarketCode, c.Line, status, c.Currency);
            db.MarketExposures.Add(row);
        }
        return row;
    }

    private async Task<OfficerDailyPerformance> PerformanceAsync(Guid officerId, ClaimEvent e, CancellationToken ct)
    {
        var date = DateOnly.FromDateTime(e.OccurredAt.UtcDateTime);
        var row = await db.OfficerDailyPerformance.FindAsync([officerId, date], ct);
        if (row is null)
        {
            row = new OfficerDailyPerformance(officerId, date, e.Claim.MarketCode);
            db.OfficerDailyPerformance.Add(row);
        }
        return row;
    }
}
