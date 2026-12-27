namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// Join row: one ScorecardAttribute an InterviewKit's interviewer(s) should focus on — capped at
/// 6 per kit, enforced in InterviewKitService (TIER0-CHUNK11-SPEC.md §0 Decision 4). A real,
/// deletable row, not append-only — picking/un-picking a focus attribute is exactly that. FKs to
/// both sides Cascade: nothing about "this kit once focused on a now-deleted attribute" needs
/// preserving the way a real rating/answer does.
/// </summary>
public class InterviewKitFocusAttribute : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "InterviewKitFocusAttributeInterviewKitIdScorecardAttributeId", columnIndex: 0, isUnique: true)]
    public Guid InterviewKitId { get; set; }

    [Required]
    [Indexed(name: "InterviewKitFocusAttributeInterviewKitIdScorecardAttributeId", columnIndex: 1, isUnique: true)]
    public Guid ScorecardAttributeId { get; set; }

    public virtual InterviewKit? InterviewKit { get; set; }

    public virtual ScorecardAttribute? ScorecardAttribute { get; set; }
}
