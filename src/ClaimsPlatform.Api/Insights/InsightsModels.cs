using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Reference;

namespace ClaimsPlatform.Api.Insights;

// Read tables in the "insights" schema. They are filled only from claim events (never from the claims tables),
// so Insights could move to its own service without changing how it gets its data. InsightsProjector writes them
// with SQL upserts; these classes are for reading.

// Open claims per officer and status. Submitted claims nobody has picked up are counted under Unassigned.
public sealed class OfficerWorkload
{
    public static readonly Guid Unassigned = Guid.Empty;

    private OfficerWorkload()
    {
    }

    public string MarketCode { get; private set; } = null!;
    public Guid OfficerId { get; private set; }
    public ClaimStatus Status { get; private set; }
    public int OpenCount { get; private set; }
}

// Open claims and their reserves per market, line and status, in the market's currency.
public sealed class MarketExposure
{
    private MarketExposure()
    {
    }

    public string MarketCode { get; private set; } = null!;
    public ClaimLine Line { get; private set; }
    public ClaimStatus Status { get; private set; }
    public string Currency { get; private set; } = null!;
    public int ClaimCount { get; private set; }
    public decimal ReserveTotal { get; private set; }
}

// One row per officer per UTC day, so performance can be summed over any period (P2).
// Closed = rejected or settled; decision = approved or rejected.
public sealed class OfficerDailyPerformance
{
    private OfficerDailyPerformance()
    {
    }

    public Guid OfficerId { get; private set; }
    public DateOnly Date { get; private set; }
    public string MarketCode { get; private set; } = null!;
    public int ClosedCount { get; private set; }
    public int ApprovedCount { get; private set; }
    public int RejectedCount { get; private set; }
    public int DecisionCount { get; private set; }

    // Sum of submitted-to-decided times, so the average can be worked out over any period.
    public long TotalDecisionSeconds { get; private set; }
}

// Events already applied. Written in the same transaction as the read-table changes, so a redelivered event is skipped.
public sealed class ProcessedEvent(Guid eventId, DateTimeOffset processedAt)
{
    public Guid EventId { get; private set; } = eventId;
    public DateTimeOffset ProcessedAt { get; private set; } = processedAt;
}
