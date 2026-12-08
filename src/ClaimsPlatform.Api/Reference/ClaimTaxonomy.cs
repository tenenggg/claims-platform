
namespace ClaimsPlatform.Api.Reference;

public enum ClaimLine
{
    Motor,
    Property,
}

public enum IncidentType
{
    Collision,
    Theft,
    Glass,
    ThirdParty,
    Fire,
    Water,
    Storm,
}

public enum RejectionReason
{
    NotCovered,
    InsufficientEvidence,
    Duplicate,
    LateNotification,
    Other,
}

// Fixed lists from ASSUMPTIONS.md (C1, C2, S3). Not configurable.
public static class ClaimTaxonomy
{
    public static readonly IReadOnlyDictionary<ClaimLine, IncidentType[]> IncidentTypesByLine =
        new Dictionary<ClaimLine, IncidentType[]>
        {
            [ClaimLine.Motor] = [IncidentType.Collision, IncidentType.Theft, IncidentType.Glass, IncidentType.ThirdParty],
            [ClaimLine.Property] = [IncidentType.Fire, IncidentType.Water, IncidentType.Storm, IncidentType.Theft],
        };

    public static readonly IReadOnlyDictionary<RejectionReason, string> RejectionReasonLabels =
        new Dictionary<RejectionReason, string>
        {
            [RejectionReason.NotCovered] = "Not covered by the policy",
            [RejectionReason.InsufficientEvidence] = "Insufficient evidence",
            [RejectionReason.Duplicate] = "Duplicate claim",
            [RejectionReason.LateNotification] = "Reported too late",
            [RejectionReason.Other] = "Other",
        };

    public static bool BelongsTo(this IncidentType type, ClaimLine line) =>
        IncidentTypesByLine[line].Contains(type);
}
