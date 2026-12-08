using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Reference;
using Shouldly;

namespace ClaimsPlatform.Api.UnitTests;

public sealed class ClaimLifecycleTests
{
    // Every row of the lifecycle table in ARCHITECTURE.md.
    public static TheoryData<ClaimStatus, ClaimAction, ClaimStatus> Allowed => new()
    {
        { ClaimStatus.Submitted, ClaimAction.PickUp, ClaimStatus.UnderReview },
        { ClaimStatus.Submitted, ClaimAction.Assign, ClaimStatus.UnderReview },
        { ClaimStatus.UnderReview, ClaimAction.RequestInfo, ClaimStatus.InfoRequested },
        { ClaimStatus.InfoRequested, ClaimAction.ProvideInfo, ClaimStatus.UnderReview },
        { ClaimStatus.UnderReview, ClaimAction.Approve, ClaimStatus.Approved },
        { ClaimStatus.UnderReview, ClaimAction.Reject, ClaimStatus.Rejected },
        { ClaimStatus.InfoRequested, ClaimAction.Reject, ClaimStatus.Rejected },
        { ClaimStatus.Approved, ClaimAction.Settle, ClaimStatus.Settled },
        { ClaimStatus.UnderReview, ClaimAction.Reassign, ClaimStatus.UnderReview },
        { ClaimStatus.InfoRequested, ClaimAction.Reassign, ClaimStatus.InfoRequested },
        { ClaimStatus.UnderReview, ClaimAction.UpdateReserve, ClaimStatus.UnderReview },
        { ClaimStatus.InfoRequested, ClaimAction.UpdateReserve, ClaimStatus.InfoRequested },
    };

    [Theory]
    [MemberData(nameof(Allowed))]
    public void Allowed_transitions_lead_to_the_documented_status(ClaimStatus from, ClaimAction action, ClaimStatus to) =>
        ClaimLifecycle.Next(from, action).ShouldBe(to);

    [Fact]
    public void The_table_has_exactly_the_documented_transitions() =>
        ClaimLifecycle.All.Count().ShouldBe(Allowed.Count);

    [Theory]
    [InlineData(ClaimStatus.Submitted, ClaimAction.Settle)]
    [InlineData(ClaimStatus.Submitted, ClaimAction.Approve)]
    [InlineData(ClaimStatus.UnderReview, ClaimAction.PickUp)]
    [InlineData(ClaimStatus.InfoRequested, ClaimAction.Approve)]
    [InlineData(ClaimStatus.Approved, ClaimAction.Reassign)]
    [InlineData(ClaimStatus.Approved, ClaimAction.Reject)]
    [InlineData(ClaimStatus.Approved, ClaimAction.UpdateReserve)]
    public void Disallowed_transitions_throw(ClaimStatus from, ClaimAction action) =>
        Should.Throw<InvalidTransitionException>(() => ClaimLifecycle.Next(from, action));

    [Theory]
    [InlineData(ClaimStatus.Rejected)]
    [InlineData(ClaimStatus.Settled)]
    public void Final_statuses_allow_nothing(ClaimStatus final)
    {
        foreach (var action in Enum.GetValues<ClaimAction>())
        {
            Should.Throw<InvalidTransitionException>(() => ClaimLifecycle.Next(final, action));
        }
    }

    [Fact]
    public void Open_statuses_are_everything_except_rejected_and_settled() =>
        ClaimLifecycle.OpenStatuses.ShouldBe(
            [ClaimStatus.Submitted, ClaimStatus.UnderReview, ClaimStatus.InfoRequested, ClaimStatus.Approved], ignoreOrder: true);

    [Fact]
    public void Pick_up_assigns_the_officer_and_records_history()
    {
        var claim = NewClaim();
        var officer = SeedData.AllUsers().Single(u => u.Id == SeedData.Users.OfficerA1);
        var now = DateTimeOffset.UtcNow;

        claim.PickUp(officer, now);

        claim.Status.ShouldBe(ClaimStatus.UnderReview);
        claim.AssignedOfficerId.ShouldBe(officer.Id);
        var entry = claim.History.Last();
        entry.Action.ShouldBe(HistoryAction.PickedUp);
        entry.FromStatus.ShouldBe(ClaimStatus.Submitted);
        entry.ToStatus.ShouldBe(ClaimStatus.UnderReview);
        entry.ActorUserId.ShouldBe(officer.Id);
        entry.ActorRole.ShouldBe(Role.Officer);
    }

    [Fact]
    public void Picking_up_twice_throws_and_leaves_the_claim_unchanged()
    {
        var claim = NewClaim();
        var first = SeedData.AllUsers().Single(u => u.Id == SeedData.Users.OfficerA1);
        var second = SeedData.AllUsers().Single(u => u.Id == SeedData.Users.OfficerA2);
        claim.PickUp(first, DateTimeOffset.UtcNow);

        Should.Throw<InvalidTransitionException>(() => claim.PickUp(second, DateTimeOffset.UtcNow));

        claim.AssignedOfficerId.ShouldBe(first.Id);
        claim.History.Count.ShouldBe(2);
    }

    private static Claim NewClaim()
    {
        var claimant = SeedData.AllUsers().Single(u => u.Id == SeedData.Users.ClaimantOne);
        var market = SeedData.AllMarkets().Single(m => m.Id == SeedData.Markets.A);
        return Claim.Submit(1, claimant, market, ClaimLine.Motor, IncidentType.Collision, new DateOnly(2026, 12, 1),
            "Description", "Location", 500m, "POL-1", "AB12 CDE", null, Guid.NewGuid(), "hash", DateTimeOffset.UtcNow);
    }
}
