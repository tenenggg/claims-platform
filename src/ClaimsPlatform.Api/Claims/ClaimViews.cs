using ClaimsPlatform.Api.Identity;
using ClaimsPlatform.Api.Reference;

namespace ClaimsPlatform.Api.Claims;

public sealed record ActorView(string DisplayName, Role Role);

public sealed record HistoryEntryView(
    ClaimStatus? FromStatus, ClaimStatus ToStatus, HistoryAction Action, ActorView Actor, string? Note, DateTimeOffset OccurredAt);

public sealed record ClaimantRejectionView(RejectionReason ReasonCode, string Label);

public sealed record StaffRejectionView(RejectionReason ReasonCode, string Label, string? Note);

public sealed record ReserveChangeView(decimal OldAmount, decimal NewAmount, string Reason, ActorView Actor, DateTimeOffset OccurredAt);

public sealed record ClaimSummary(
    Guid Id, string Reference, ClaimStatus Status, ClaimLine Line, IncidentType IncidentType,
    string MarketCode, decimal AmountClaimed, string Currency, DateTimeOffset SubmittedAt);

public sealed record StaffClaimSummary(
    Guid Id, string Reference, ClaimStatus Status, ClaimLine Line, IncidentType IncidentType,
    string MarketCode, decimal AmountClaimed, string Currency, DateTimeOffset SubmittedAt,
    UserSummary? AssignedOfficer);

// What a claimant sees: no reserves, reserve changes, internal notes or reassignments.
public sealed record ClaimantClaimView(
    Guid Id, string Reference, ClaimStatus Status, ClaimLine Line, IncidentType IncidentType,
    string MarketCode, decimal AmountClaimed, string Currency, DateTimeOffset SubmittedAt,
    DateOnly IncidentDate, string Description, string Location, string PolicyNumber,
    string? VehicleRegistration, string? PropertyAddress, decimal? ApprovedAmount,
    ClaimantRejectionView? Rejection, DateTimeOffset? DecidedAt, DateTimeOffset? SettledAt,
    IReadOnlyList<HistoryEntryView> History);

public sealed record StaffClaimView(
    Guid Id, string Reference, ClaimStatus Status, ClaimLine Line, IncidentType IncidentType,
    string MarketCode, decimal AmountClaimed, string Currency, DateTimeOffset SubmittedAt,
    UserSummary? AssignedOfficer,
    DateOnly IncidentDate, string Description, string Location, string PolicyNumber,
    string? VehicleRegistration, string? PropertyAddress, decimal? ApprovedAmount,
    StaffRejectionView? Rejection, DateTimeOffset? DecidedAt, DateTimeOffset? SettledAt,
    IReadOnlyList<HistoryEntryView> History,
    UserSummary Claimant, decimal CurrentReserve, IReadOnlyList<ReserveChangeView> ReserveChanges);

// Maps a claim loaded with Market, Claimant, AssignedOfficer and History.Actor.
public static class ClaimViews
{
    public static ClaimSummary Summary(Claim c) =>
        new(c.Id, c.Reference, c.Status, c.Line, c.IncidentType, c.Market.Code, c.AmountClaimed, c.Currency, c.SubmittedAt);

    public static StaffClaimSummary StaffSummary(Claim c) =>
        new(c.Id, c.Reference, c.Status, c.Line, c.IncidentType, c.Market.Code, c.AmountClaimed, c.Currency, c.SubmittedAt,
            c.AssignedOfficer is null ? null : UserSummary.From(c.AssignedOfficer));

    public static ClaimantClaimView ForClaimant(Claim c) =>
        new(c.Id, c.Reference, c.Status, c.Line, c.IncidentType, c.Market.Code, c.AmountClaimed, c.Currency, c.SubmittedAt,
            c.IncidentDate, c.Description, c.Location, c.PolicyNumber, c.VehicleRegistration, c.PropertyAddress, c.ApprovedAmount,
            c.RejectionReasonCode is { } reason ? new ClaimantRejectionView(reason, ClaimTaxonomy.RejectionReasonLabels[reason]) : null,
            c.DecidedAt, c.SettledAt,
            History(c.History.Where(h => h.IsVisibleToClaimant)));

    public static StaffClaimView ForStaff(Claim c) =>
        new(c.Id, c.Reference, c.Status, c.Line, c.IncidentType, c.Market.Code, c.AmountClaimed, c.Currency, c.SubmittedAt,
            c.AssignedOfficer is null ? null : UserSummary.From(c.AssignedOfficer),
            c.IncidentDate, c.Description, c.Location, c.PolicyNumber, c.VehicleRegistration, c.PropertyAddress, c.ApprovedAmount,
            c.RejectionReasonCode is { } reason ? new StaffRejectionView(reason, ClaimTaxonomy.RejectionReasonLabels[reason], c.RejectionNote) : null,
            c.DecidedAt, c.SettledAt,
            History(c.History),
            UserSummary.From(c.Claimant), c.CurrentReserve,
            // Reserve changes arrive in slice 3.
            []);

    private static List<HistoryEntryView> History(IEnumerable<ClaimStatusHistory> entries) =>
        entries.OrderBy(h => h.OccurredAt)
            .Select(h => new HistoryEntryView(h.FromStatus, h.ToStatus, h.Action, new ActorView(h.Actor.DisplayName, h.ActorRole), h.Note, h.OccurredAt))
            .ToList();
}
