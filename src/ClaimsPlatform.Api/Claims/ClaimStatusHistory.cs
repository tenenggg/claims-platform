using System.Text.Json.Serialization;
using ClaimsPlatform.Api.Identity;

namespace ClaimsPlatform.Api.Claims;

public enum HistoryAction
{
    [JsonStringEnumMemberName("submitted")] Submitted,
    [JsonStringEnumMemberName("picked_up")] PickedUp,
    [JsonStringEnumMemberName("assigned")] Assigned,
    [JsonStringEnumMemberName("reassigned")] Reassigned,
    [JsonStringEnumMemberName("info_requested")] InfoRequested,
    [JsonStringEnumMemberName("info_provided")] InfoProvided,
    [JsonStringEnumMemberName("reserve_changed")] ReserveChanged,
    [JsonStringEnumMemberName("approved")] Approved,
    [JsonStringEnumMemberName("rejected")] Rejected,
    [JsonStringEnumMemberName("settled")] Settled,
}

public sealed class ClaimStatusHistory
{
    private ClaimStatusHistory()
    {
    }

    public ClaimStatusHistory(
        Guid claimId,
        HistoryAction action,
        ClaimStatus? fromStatus,
        ClaimStatus toStatus,
        Guid actorUserId,
        Role actorRole,
        string? note,
        DateTimeOffset occurredAt)
    {
        Id = Guid.CreateVersion7();
        ClaimId = claimId;
        Action = action;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        ActorUserId = actorUserId;
        ActorRole = actorRole;
        Note = note;
        OccurredAt = occurredAt;
    }

    public Guid Id { get; private set; }
    public Guid ClaimId { get; private set; }
    public HistoryAction Action { get; private set; }
    public ClaimStatus? FromStatus { get; private set; }
    public ClaimStatus ToStatus { get; private set; }
    public Guid ActorUserId { get; private set; }
    public User Actor { get; private set; } = null!;
    public Role ActorRole { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    // Claimants don't see internal entries (ARCHITECTURE.md, API contract).
    public bool IsVisibleToClaimant => Action is not (HistoryAction.Reassigned or HistoryAction.ReserveChanged);
}
