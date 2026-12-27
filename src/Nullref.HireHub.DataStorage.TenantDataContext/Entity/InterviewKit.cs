namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// What one InterviewPanel's interviewers see and fill out — 1:1 with an InterviewPanel
/// (TIER0-CHUNK11-SPEC.md §0 Decision 3), schema-enforced via a unique index on
/// InterviewPanelId, not only a service-layer check. No second "one interview" concept was
/// invented; InterviewPanel (TIER0-CHUNK10-SPEC.md) already models exactly that.
/// </summary>
public class InterviewKit : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 200;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(isUnique: true)]
    public Guid InterviewPanelId { get; set; }

    [MaxLength(MaxLengthValues.Name)]
    public string? Name { get; set; }

    public virtual InterviewPanel? InterviewPanel { get; set; }

    public virtual ICollection<InterviewKitFocusAttribute> FocusAttributes { get; set; } = new List<InterviewKitFocusAttribute>();

    public virtual ICollection<CustomQuestion> CustomQuestions { get; set; } = new List<CustomQuestion>();
}
