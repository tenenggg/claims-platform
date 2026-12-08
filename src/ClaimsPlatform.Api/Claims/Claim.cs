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
    private readonly List<ReserveChange> _reserveChanges = [];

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
    public IReadOnlyList<ReserveChange> ReserveChanges => _reserveChanges;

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

    // Each action checks the transition and its rules before changing anything,
    // so a rejected action leaves the claim as it was.

    public void PickUp(User officer, DateTimeOffset now)
    {
        var to = ClaimLifecycle.Next(Status, ClaimAction.PickUp);
        AssignedOfficerId = officer.Id;
        MoveTo(to, HistoryAction.PickedUp, officer, note: null, now);
    }

    public void Assign(User manager, User officer, DateTimeOffset now)
    {
        var isFirstAssignment = Status == ClaimStatus.Submitted;
        var to = ClaimLifecycle.Next(Status, isFirstAssignment ? ClaimAction.Assign : ClaimAction.Reassign);
        if (officer.Role != Role.Officer || officer.MarketId != MarketId)
        {
            throw new ClaimRuleException("officerId", "The officer must be an officer in the claim's market.");
        }
        if (officer.Id == AssignedOfficerId)
        {
            throw new ClaimRuleException("officerId", "The claim is already assigned to this officer.");
        }

        var note = isFirstAssignment
            ? $"Assigned to {officer.DisplayName}"
            : $"Reassigned from {AssignedOfficer?.DisplayName ?? "unknown"} to {officer.DisplayName}";
        AssignedOfficerId = officer.Id;
        AssignedOfficer = officer;
        MoveTo(to, isFirstAssignment ? HistoryAction.Assigned : HistoryAction.Reassigned, manager, note, now);
    }

    public void RequestInfo(User officer, string message, DateTimeOffset now) =>
        MoveTo(ClaimLifecycle.Next(Status, ClaimAction.RequestInfo), HistoryAction.InfoRequested, officer, message, now);

    public void ProvideInfo(User claimant, string message, DateTimeOffset now) =>
        MoveTo(ClaimLifecycle.Next(Status, ClaimAction.ProvideInfo), HistoryAction.InfoProvided, claimant, message, now);

    public void UpdateReserve(User officer, decimal amount, string reason, DateTimeOffset now)
    {
        var to = ClaimLifecycle.Next(Status, ClaimAction.UpdateReserve);
        if (amount == CurrentReserve)
        {
            throw new ClaimRuleException("amount", "The reserve is already this amount.");
        }

        var old = CurrentReserve;
        ChangeReserve(amount, reason, officer, now);
        MoveTo(to, HistoryAction.ReserveChanged, officer, $"{old:0.00} -> {amount:0.00}: {reason}", now);
    }

    public void Approve(User officer, decimal approvedAmount, string? note, DateTimeOffset now)
    {
        var to = ClaimLifecycle.Next(Status, ClaimAction.Approve);
        if (approvedAmount > AmountClaimed)
        {
            throw new ClaimRuleException("approvedAmount", "The approved amount can't be more than the amount claimed.");
        }

        ApprovedAmount = approvedAmount;
        DecidedAt = now;
        ChangeReserve(approvedAmount, "Approved", officer, now);
        MoveTo(to, HistoryAction.Approved, officer, note, now);
    }

    public void Reject(User officer, RejectionReason reason, string note, DateTimeOffset now)
    {
        var to = ClaimLifecycle.Next(Status, ClaimAction.Reject);
        RejectionReasonCode = reason;
        RejectionNote = note;
        DecidedAt = now;
        ChangeReserve(0m, "Rejected", officer, now);
        MoveTo(to, HistoryAction.Rejected, officer, note, now);
    }

    public void Settle(User officer, DateTimeOffset now)
    {
        var to = ClaimLifecycle.Next(Status, ClaimAction.Settle);
        SettledAt = now;
        ChangeReserve(0m, "Settled", officer, now);
        MoveTo(to, HistoryAction.Settled, officer, note: null, now);
    }

    private void ChangeReserve(decimal amount, string reason, User actor, DateTimeOffset now)
    {
        if (amount == CurrentReserve)
        {
            return;
        }

        _reserveChanges.Add(new ReserveChange(Id, CurrentReserve, amount, reason, actor.Id, now));
        CurrentReserve = amount;
    }

    private void MoveTo(ClaimStatus to, HistoryAction action, User actor, string? note, DateTimeOffset now)
    {
        var from = Status;
        Status = to;
        _history.Add(new ClaimStatusHistory(Id, action, from, to, actor.Id, actor.Role, note, now));
    }
}
