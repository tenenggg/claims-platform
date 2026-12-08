using ClaimsPlatform.Api.Claims;
using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Reference;
using Shouldly;

namespace ClaimsPlatform.Api.UnitTests;

public sealed class ClaimActionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
    private static User Claimant => UserById(SeedData.Users.ClaimantOne);
    private static User OfficerA1 => UserById(SeedData.Users.OfficerA1);
    private static User OfficerA2 => UserById(SeedData.Users.OfficerA2);
    private static User OfficerB1 => UserById(SeedData.Users.OfficerB1);
    private static User Manager => UserById(SeedData.Users.ManagerOne);

    [Fact]
    public void Request_and_provide_info_move_between_statuses_with_notes()
    {
        var claim = PickedUp();

        claim.RequestInfo(OfficerA1, "Please send photos.", Now);
        claim.Status.ShouldBe(ClaimStatus.InfoRequested);
        claim.History.Last().Note.ShouldBe("Please send photos.");

        claim.ProvideInfo(Claimant, "Photos attached.", Now);
        claim.Status.ShouldBe(ClaimStatus.UnderReview);
        claim.History.Last().Action.ShouldBe(HistoryAction.InfoProvided);
        claim.History.Last().ActorRole.ShouldBe(Role.Claimant);
    }

    [Fact]
    public void Update_reserve_records_a_change_and_a_history_entry()
    {
        var claim = PickedUp(amount: 1000m);

        claim.UpdateReserve(OfficerA1, 800m, "Repair quote received", Now);

        claim.CurrentReserve.ShouldBe(800m);
        claim.Status.ShouldBe(ClaimStatus.UnderReview);
        var change = claim.ReserveChanges.ShouldHaveSingleItem();
        (change.OldAmount, change.NewAmount, change.Reason).ShouldBe((1000m, 800m, "Repair quote received"));
        claim.History.Last().Action.ShouldBe(HistoryAction.ReserveChanged);
    }

    [Fact]
    public void Update_reserve_to_the_same_amount_is_a_rule_error()
    {
        var claim = PickedUp(amount: 1000m);

        Should.Throw<ClaimRuleException>(() => claim.UpdateReserve(OfficerA1, 1000m, "No change", Now)).Field.ShouldBe("amount");
        claim.ReserveChanges.ShouldBeEmpty();
    }

    [Fact]
    public void Approve_sets_the_amount_reserve_and_decision_time()
    {
        var claim = PickedUp(amount: 1000m);

        claim.Approve(OfficerA1, 900m, "Approved after inspection.", Now);

        claim.Status.ShouldBe(ClaimStatus.Approved);
        claim.ApprovedAmount.ShouldBe(900m);
        claim.CurrentReserve.ShouldBe(900m);
        claim.DecidedAt.ShouldBe(Now);
        claim.ReserveChanges.ShouldHaveSingleItem().Reason.ShouldBe("Approved");
        claim.History.Last().Note.ShouldBe("Approved after inspection.");
    }

    [Fact]
    public void Approving_more_than_the_amount_claimed_is_a_rule_error_and_changes_nothing()
    {
        var claim = PickedUp(amount: 1000m);

        Should.Throw<ClaimRuleException>(() => claim.Approve(OfficerA1, 1000.01m, null, Now)).Field.ShouldBe("approvedAmount");
        claim.Status.ShouldBe(ClaimStatus.UnderReview);
        claim.ApprovedAmount.ShouldBeNull();
    }

    [Fact]
    public void Reject_from_info_requested_clears_the_reserve()
    {
        var claim = PickedUp(amount: 1000m);
        claim.RequestInfo(OfficerA1, "Please send photos.", Now);

        claim.Reject(OfficerA1, RejectionReason.InsufficientEvidence, "No reply after 30 days.", Now);

        claim.Status.ShouldBe(ClaimStatus.Rejected);
        claim.CurrentReserve.ShouldBe(0m);
        claim.RejectionReasonCode.ShouldBe(RejectionReason.InsufficientEvidence);
        claim.RejectionNote.ShouldBe("No reply after 30 days.");
        claim.DecidedAt.ShouldBe(Now);
    }

    [Fact]
    public void Settle_clears_the_reserve_and_records_settlement_time()
    {
        var claim = PickedUp(amount: 1000m);
        claim.Approve(OfficerA1, 1000m, null, Now);

        claim.Settle(OfficerA1, Now.AddDays(1));

        claim.Status.ShouldBe(ClaimStatus.Settled);
        claim.CurrentReserve.ShouldBe(0m);
        claim.SettledAt.ShouldBe(Now.AddDays(1));
        // Approving at the full amount doesn't change the reserve, so only settling records a change.
        claim.ReserveChanges.ShouldHaveSingleItem().Reason.ShouldBe("Settled");
    }

    [Fact]
    public void Assign_on_a_submitted_claim_is_a_first_assignment()
    {
        var claim = NewClaim();

        claim.Assign(Manager, OfficerA1, Now);

        claim.Status.ShouldBe(ClaimStatus.UnderReview);
        claim.AssignedOfficerId.ShouldBe(OfficerA1.Id);
        claim.History.Last().Action.ShouldBe(HistoryAction.Assigned);
        claim.History.Last().ActorRole.ShouldBe(Role.Manager);
    }

    [Fact]
    public void Assign_on_a_claim_in_progress_is_a_reassignment_without_status_change()
    {
        var claim = PickedUp();
        claim.RequestInfo(OfficerA1, "Please send photos.", Now);

        claim.Assign(Manager, OfficerA2, Now);

        claim.Status.ShouldBe(ClaimStatus.InfoRequested);
        claim.AssignedOfficerId.ShouldBe(OfficerA2.Id);
        var entry = claim.History.Last();
        entry.Action.ShouldBe(HistoryAction.Reassigned);
        entry.FromStatus.ShouldBe(ClaimStatus.InfoRequested);
        entry.ToStatus.ShouldBe(ClaimStatus.InfoRequested);
    }

    [Fact]
    public void Assign_rejects_an_officer_from_another_market_or_the_current_officer()
    {
        var claim = PickedUp();

        Should.Throw<ClaimRuleException>(() => claim.Assign(Manager, OfficerB1, Now)).Field.ShouldBe("officerId");
        Should.Throw<ClaimRuleException>(() => claim.Assign(Manager, OfficerA1, Now)).Field.ShouldBe("officerId");
        claim.AssignedOfficerId.ShouldBe(OfficerA1.Id);
    }

    [Fact]
    public void Approved_claims_cant_be_reassigned()
    {
        var claim = PickedUp();
        claim.Approve(OfficerA1, 100m, null, Now);

        Should.Throw<InvalidTransitionException>(() => claim.Assign(Manager, OfficerA2, Now));
    }

    private static Claim NewClaim(decimal amount = 500m) =>
        Claim.Submit(1, Claimant, SeedData.AllMarkets().Single(m => m.Id == SeedData.Markets.A), ClaimLine.Motor, IncidentType.Collision,
            new DateOnly(2026, 12, 1), "Description", "Location", amount, "POL-1", "AB12 CDE", null, Guid.NewGuid(), "hash", Now);

    private static Claim PickedUp(decimal amount = 500m)
    {
        var claim = NewClaim(amount);
        claim.PickUp(OfficerA1, Now);
        return claim;
    }

    private static User UserById(Guid id) => SeedData.AllUsers().Single(u => u.Id == id);
}
