using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Reference;

namespace ClaimsPlatform.Api.Insights;

// Read tables in the "insights" schema. They are filled only from claim events (never from the claims tables),
// so Insights could move to its own service without changing how it gets its data.

// Open claims per officer and status. Submitted claims nobody has picked up are counted under Unassigned.
public sealed class OfficerWorkload
{
    public static readonly Guid Unassigned = Guid.Empty;

    private OfficerWorkload()
    {
    }

    public OfficerWorkload(string marketCode, Guid officerId, ClaimStatus status)
    {
        MarketCode = marketCode;
        OfficerId = officerId;
        Status = status;
    }

    public string MarketCode { get; private set; } = null!;
    public Guid OfficerId { get; private set; }
    public ClaimStatus Status { get; private set; }
    public int OpenCount { get; private set; }

    public void Add(int delta) => OpenCount += delta;
}

// Open claims and their reserves per market, line and status, in the market's currency.
public sealed class MarketExposure
{
    private MarketExposure()
    {
    }

    public MarketExposure(string marketCode, ClaimLine line, ClaimStatus status, string currency)
    {
        MarketCode = marketCode;
        Line = line;
        Status = status;
        Currency = currency;
    }

    public string MarketCode { get; private set; } = null!;
    public ClaimLine Line { get; private set; }
    public ClaimStatus Status { get; private set; }
    public string Currency { get; private set; } = null!;
    public int ClaimCount { get; private set; }
    public decimal ReserveTotal { get; private set; }

    public void Add(int claims, decimal reserve)
    {
        ClaimCount += claims;
        ReserveTotal += reserve;
    }
}

// One row per officer per UTC day, so performance can be summed over any period (P2).
// Closed = rejected or settled; decision = approved or rejected.
public sealed class OfficerDailyPerformance
{
    private OfficerDailyPerformance()
    {
    }

    public OfficerDailyPerformance(Guid officerId, DateOnly date, string marketCode)
    {
        OfficerId = officerId;
        Date = date;
        MarketCode = marketCode;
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

    public void RecordDecision(bool approved, TimeSpan timeToDecision)
    {
        DecisionCount++;
        if (approved) ApprovedCount++;
        else RejectedCount++;
        TotalDecisionSeconds += (long)Math.Max(0, timeToDecision.TotalSeconds);
    }

    public void RecordClosed() => ClosedCount++;
}

// Events already applied. Written in the same transaction as the read-table changes, so a redelivered event is skipped.
public sealed class ProcessedEvent(Guid eventId, DateTimeOffset processedAt)
{
    public Guid EventId { get; private set; } = eventId;
    public DateTimeOffset ProcessedAt { get; private set; } = processedAt;
}
