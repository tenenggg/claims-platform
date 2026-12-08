using ClaimsPlatform.Api.Reference;

namespace ClaimsPlatform.Api.Claims;

public static class ClaimEventTypes
{
    public const string ClaimSubmitted = nameof(ClaimSubmitted);
    public const string ClaimAssigned = nameof(ClaimAssigned);
    public const string InfoRequested = nameof(InfoRequested);
    public const string InfoProvided = nameof(InfoProvided);
    public const string ReserveChanged = nameof(ReserveChanged);
    public const string ClaimApproved = nameof(ClaimApproved);
    public const string ClaimRejected = nameof(ClaimRejected);
    public const string ClaimSettled = nameof(ClaimSettled);

    public static string For(HistoryAction action) => action switch
    {
        HistoryAction.Submitted => ClaimSubmitted,
        HistoryAction.PickedUp or HistoryAction.Assigned or HistoryAction.Reassigned => ClaimAssigned,
        HistoryAction.InfoRequested => InfoRequested,
        HistoryAction.InfoProvided => InfoProvided,
        HistoryAction.ReserveChanged => ReserveChanged,
        HistoryAction.Approved => ClaimApproved,
        HistoryAction.Rejected => ClaimRejected,
        HistoryAction.Settled => ClaimSettled,
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
    };
}

// The message published to Kafka. It carries the claim's state before and after the change, so consumers
// can update their read models from the event alone. Free text (messages, notes, descriptions) is left out.
public sealed record ClaimEvent(
    Guid EventId,
    string EventType,
    int Version,
    DateTimeOffset OccurredAt,
    Guid ClaimId,
    ClaimSnapshot Claim)
{
    public const int CurrentVersion = 1;
}

public sealed record ClaimSnapshot(
    string Reference,
    string MarketCode,
    ClaimLine Line,
    string Currency,
    ClaimStatus Status,
    ClaimStatus? PreviousStatus,
    Guid? AssignedOfficerId,
    Guid? PreviousOfficerId,
    decimal CurrentReserve,
    decimal PreviousReserve,
    decimal AmountClaimed,
    decimal? ApprovedAmount,
    DateTimeOffset SubmittedAt,
    DateTimeOffset? DecidedAt);
