using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Reference;

namespace ClaimsPlatform.Api.Claims;

public enum ClaimStatus
{
    Submitted,
    UnderReview,
    InfoRequested,
    Approved,
    Rejected,
    Settled,
}

public sealed class Claim
{
    private readonly List<ClaimStatusHistory> _history = [];

    private Claim()
    {
    }

    public Guid Id { get; private set; }

    // Filled by a database sequence; shown to people as Reference.
    public long Number { get; private set; }
    public string Reference => $"CLM-{Number:D6}";

    public Guid ClaimantId { get; private set; }
    public User Claimant { get; private set; } = null!;
    public Guid MarketId { get; private set; }
    public Market Market { get; private set; } = null!;

    public ClaimLine Line { get; private set; }
    public IncidentType IncidentType { get; private set; }
    public DateOnly IncidentDate { get; private set; }
    public string Description { get; private set; } = null!;
    public string Location { get; private set; } = null!;
    public decimal AmountClaimed { get; private set; }
    public string Currency { get; private set; } = null!;
    public string PolicyNumber { get; private set; } = null!;
    public string? VehicleRegistration { get; private set; }
    public string? PropertyAddress { get; private set; }

    public ClaimStatus Status { get; private set; }
    public Guid? AssignedOfficerId { get; private set; }
    public User? AssignedOfficer { get; private set; }
    public decimal CurrentReserve { get; private set; }
    public decimal? ApprovedAmount { get; private set; }
    public RejectionReason? RejectionReasonCode { get; private set; }
    public string? RejectionNote { get; private set; }

    public DateTimeOffset SubmittedAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public DateTimeOffset? SettledAt { get; private set; }

    public Guid IdempotencyKey { get; private set; }
    public string RequestHash { get; private set; } = null!;

    // Row version (Postgres xmin): a save fails if someone else changed the claim since it was read.
    public uint Version { get; private set; }

    public IReadOnlyList<ClaimStatusHistory> History => _history;

    public static Claim Submit(
        User claimant,
        Market market,
        ClaimLine line,
        IncidentType incidentType,
        DateOnly incidentDate,
        string description,
        string location,
        decimal amountClaimed,
        string policyNumber,
        string? vehicleRegistration,
        string? propertyAddress,
        Guid idempotencyKey,
        string requestHash,
        DateTimeOffset now)
    {
        var claim = new Claim
        {
            Id = Guid.CreateVersion7(),
            ClaimantId = claimant.Id,
            MarketId = market.Id,
            Line = line,
            IncidentType = incidentType,
            IncidentDate = incidentDate,
            Description = description.Trim(),
            Location = location.Trim(),
            AmountClaimed = amountClaimed,
            Currency = market.Currency,
            PolicyNumber = policyNumber.Trim(),
            // Only the field for this line is kept (C3).
            VehicleRegistration = line == ClaimLine.Motor ? vehicleRegistration?.Trim() : null,
            PropertyAddress = line == ClaimLine.Property ? propertyAddress?.Trim() : null,
            Status = ClaimStatus.Submitted,
            // The reserve starts at the amount claimed (E2).
            CurrentReserve = amountClaimed,
            SubmittedAt = now,
            IdempotencyKey = idempotencyKey,
            RequestHash = requestHash,
        };

        claim._history.Add(new ClaimStatusHistory(
            claim.Id, HistoryAction.Submitted, fromStatus: null, ClaimStatus.Submitted, claimant.Id, claimant.Role, note: null, now));

        return claim;
    }

    public void PickUp(User officer, DateTimeOffset now)
    {
        var from = Status;
        Status = ClaimLifecycle.Next(from, ClaimAction.PickUp);
        AssignedOfficerId = officer.Id;
        _history.Add(new ClaimStatusHistory(Id, HistoryAction.PickedUp, from, Status, officer.Id, officer.Role, note: null, now));
    }
}
