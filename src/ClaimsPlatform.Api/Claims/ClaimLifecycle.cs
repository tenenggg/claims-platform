namespace ClaimsPlatform.Api.Claims;

public enum ClaimAction
{
    PickUp,
    Assign,
    Reassign,
    RequestInfo,
    ProvideInfo,
    UpdateReserve,
    Approve,
    Reject,
    Settle,
}

// The claim lifecycle from ARCHITECTURE.md as data: (current status, action) -> new status.
// Who may perform an action is checked by the endpoints; this table only decides what's allowed from where.
public static class ClaimLifecycle
{
    private static readonly Dictionary<(ClaimStatus From, ClaimAction Action), ClaimStatus> Transitions = new()
    {
        [(ClaimStatus.Submitted, ClaimAction.PickUp)] = ClaimStatus.UnderReview,
        [(ClaimStatus.Submitted, ClaimAction.Assign)] = ClaimStatus.UnderReview,
        [(ClaimStatus.UnderReview, ClaimAction.RequestInfo)] = ClaimStatus.InfoRequested,
        [(ClaimStatus.InfoRequested, ClaimAction.ProvideInfo)] = ClaimStatus.UnderReview,
        [(ClaimStatus.UnderReview, ClaimAction.Approve)] = ClaimStatus.Approved,
        [(ClaimStatus.UnderReview, ClaimAction.Reject)] = ClaimStatus.Rejected,
        [(ClaimStatus.InfoRequested, ClaimAction.Reject)] = ClaimStatus.Rejected,
        [(ClaimStatus.Approved, ClaimAction.Settle)] = ClaimStatus.Settled,

        // Actions that don't change the status.
        [(ClaimStatus.UnderReview, ClaimAction.Reassign)] = ClaimStatus.UnderReview,
        [(ClaimStatus.InfoRequested, ClaimAction.Reassign)] = ClaimStatus.InfoRequested,
        [(ClaimStatus.UnderReview, ClaimAction.UpdateReserve)] = ClaimStatus.UnderReview,
        [(ClaimStatus.InfoRequested, ClaimAction.UpdateReserve)] = ClaimStatus.InfoRequested,
    };

    public static IEnumerable<(ClaimStatus From, ClaimAction Action, ClaimStatus To)> All =>
        Transitions.Select(t => (t.Key.From, t.Key.Action, t.Value));

    public static ClaimStatus Next(ClaimStatus from, ClaimAction action) =>
        Transitions.TryGetValue((from, action), out var to) ? to : throw new InvalidTransitionException(from, action);

    // Open claims count toward workload and exposure (E1).
    public static bool IsOpen(ClaimStatus status) => status is not (ClaimStatus.Rejected or ClaimStatus.Settled);

    public static readonly ClaimStatus[] OpenStatuses = Enum.GetValues<ClaimStatus>().Where(IsOpen).ToArray();
}

public sealed class InvalidTransitionException(ClaimStatus from, ClaimAction action)
    : InvalidOperationException($"Can't {action} a claim that is {from}.")
{
    public ClaimStatus From { get; } = from;
    public ClaimAction Action { get; } = action;
}
