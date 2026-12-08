using ClaimsPlatform.Api.Identity;

namespace ClaimsPlatform.Api.Claims;

// Every change to a claim's reserve, explicit or caused by a decision (E2).
public sealed class ReserveChange
{
    private ReserveChange()
    {
    }

    public ReserveChange(Guid claimId, decimal oldAmount, decimal newAmount, string reason, Guid actorUserId, DateTimeOffset occurredAt)
    {
        Id = Guid.CreateVersion7();
        ClaimId = claimId;
        OldAmount = oldAmount;
        NewAmount = newAmount;
        Reason = reason;
        ActorUserId = actorUserId;
        OccurredAt = occurredAt;
    }

    public Guid Id { get; private set; }
    public Guid ClaimId { get; private set; }
    public decimal OldAmount { get; private set; }
    public decimal NewAmount { get; private set; }
    public string Reason { get; private set; } = null!;
    public Guid ActorUserId { get; private set; }
    public User Actor { get; private set; } = null!;
    public DateTimeOffset OccurredAt { get; private set; }
}

// A request that is well-formed but breaks a rule that depends on the claim (reported as 400 on a field).
public sealed class ClaimRuleException(string field, string message) : InvalidOperationException(message)
{
    public string Field { get; } = field;
}
