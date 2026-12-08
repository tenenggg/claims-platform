using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Outbox;
using ClaimsPlatform.Api.Reference;
using Confluent.Kafka;
using Shouldly;

namespace ClaimsPlatform.Api.UnitTests;

public sealed class ClaimEventTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
    private static User U(Guid id) => SeedData.AllUsers().Single(u => u.Id == id);

    [Fact]
    public void Submit_raises_claim_submitted_with_the_initial_state()
    {
        var claim = NewClaim();

        var e = claim.PendingEvents.ShouldHaveSingleItem();
        e.EventType.ShouldBe(ClaimEventTypes.ClaimSubmitted);
        e.Version.ShouldBe(1);
        e.ClaimId.ShouldBe(claim.Id);
        e.Claim.Reference.ShouldBe("CLM-000042");
        e.Claim.MarketCode.ShouldBe("MKT-A");
        e.Claim.Status.ShouldBe(ClaimStatus.Submitted);
        e.Claim.PreviousStatus.ShouldBeNull();
        e.Claim.CurrentReserve.ShouldBe(1000m);
        e.Claim.PreviousReserve.ShouldBe(0m);
    }

    [Fact]
    public void Each_action_raises_one_event_with_before_and_after_state()
    {
        var claim = NewClaim();
        var officer = U(SeedData.Users.OfficerA1);

        claim.PickUp(officer, Now);
        Last(claim).ShouldSatisfyAllConditions(
            e => e.EventType.ShouldBe(ClaimEventTypes.ClaimAssigned),
            e => e.Claim.PreviousStatus.ShouldBe(ClaimStatus.Submitted),
            e => e.Claim.Status.ShouldBe(ClaimStatus.UnderReview),
            e => e.Claim.PreviousOfficerId.ShouldBeNull(),
            e => e.Claim.AssignedOfficerId.ShouldBe(officer.Id));

        claim.Assign(U(SeedData.Users.ManagerOne), U(SeedData.Users.OfficerA2), Now);
        Last(claim).ShouldSatisfyAllConditions(
            e => e.EventType.ShouldBe(ClaimEventTypes.ClaimAssigned),
            e => e.Claim.PreviousOfficerId.ShouldBe(officer.Id),
            e => e.Claim.AssignedOfficerId.ShouldBe(SeedData.Users.OfficerA2));

        var a2 = U(SeedData.Users.OfficerA2);
        claim.RequestInfo(a2, "Photos please", Now);
        Last(claim).EventType.ShouldBe(ClaimEventTypes.InfoRequested);
        claim.ProvideInfo(U(SeedData.Users.ClaimantOne), "Attached", Now);
        Last(claim).EventType.ShouldBe(ClaimEventTypes.InfoProvided);

        claim.UpdateReserve(a2, 800m, "Quote", Now);
        Last(claim).ShouldSatisfyAllConditions(
            e => e.EventType.ShouldBe(ClaimEventTypes.ReserveChanged),
            e => e.Claim.PreviousReserve.ShouldBe(1000m),
            e => e.Claim.CurrentReserve.ShouldBe(800m));

        claim.Approve(a2, 750m, null, Now);
        Last(claim).ShouldSatisfyAllConditions(
            e => e.EventType.ShouldBe(ClaimEventTypes.ClaimApproved),
            e => e.Claim.ApprovedAmount.ShouldBe(750m),
            e => e.Claim.DecidedAt.ShouldBe(Now));

        claim.Settle(a2, Now);
        Last(claim).ShouldSatisfyAllConditions(
            e => e.EventType.ShouldBe(ClaimEventTypes.ClaimSettled),
            e => e.Claim.PreviousReserve.ShouldBe(750m),
            e => e.Claim.CurrentReserve.ShouldBe(0m));

        claim.PendingEvents.Count.ShouldBe(8);
    }

    [Fact]
    public void Reject_raises_claim_rejected()
    {
        var claim = NewClaim();
        var officer = U(SeedData.Users.OfficerA1);
        claim.PickUp(officer, Now);

        claim.Reject(officer, RejectionReason.NotCovered, "Excluded", Now);

        Last(claim).EventType.ShouldBe(ClaimEventTypes.ClaimRejected);
        Last(claim).Claim.CurrentReserve.ShouldBe(0m);
    }

    [Fact]
    public void A_failed_action_raises_nothing()
    {
        var claim = NewClaim();
        var officer = U(SeedData.Users.OfficerA1);
        claim.PickUp(officer, Now);
        var before = claim.PendingEvents.Count;

        Should.Throw<ClaimRuleException>(() => claim.Approve(officer, 5000m, null, Now));
        Should.Throw<InvalidTransitionException>(() => claim.Settle(officer, Now));

        claim.PendingEvents.Count.ShouldBe(before);
    }

    [Theory]
    [InlineData(ErrorCode.Local_Transport, true)]
    [InlineData(ErrorCode.Local_AllBrokersDown, true)]
    [InlineData(ErrorCode.Local_MsgTimedOut, true)]
    [InlineData(ErrorCode.LeaderNotAvailable, true)]
    [InlineData(ErrorCode.MsgSizeTooLarge, false)]
    [InlineData(ErrorCode.TopicAuthorizationFailed, false)]
    public void Only_broker_and_network_errors_are_transient(ErrorCode code, bool transient) =>
        OutboxPublisher.IsTransient(code).ShouldBe(transient);

    private static ClaimEvent Last(Claim claim) => claim.PendingEvents[^1];

    private static Claim NewClaim() =>
        Claim.Submit(42, U(SeedData.Users.ClaimantOne), SeedData.AllMarkets().Single(m => m.Id == SeedData.Markets.A),
            ClaimLine.Motor, IncidentType.Collision, new DateOnly(2026, 12, 1), "Description", "Location", 1000m,
            "POL-1", "AB12 CDE", null, Guid.NewGuid(), "hash", Now);
}
