namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One screener question on one Job's public application form (TIER0-CHUNK7-SPEC.md §0 Decision
/// 1) — a join entity over the tenant-wide CustomField, the same shape decision Chunk 2 made for
/// JobRoleActor: small and typed, scoped to Job, not a redesign of CustomField itself.
/// CustomField stays tenant-wide with no job-scoping concept at all; a job "asks" a subset of the
/// tenant's fields by having a JobCustomField row for each one, in DisplayOrder.
///
/// IsRequiredOverride null means "use CustomField.IsRequired" for this job's form; true/false
/// overrides it for this job only (e.g. a field optional tenant-wide but mandatory for one
/// safety-sensitive role). Enforced only by AnonymousApplicationService.Submit — see
/// CustomField.IsRequired's own doc comment and TIER0-CHUNK7-SPEC.md §0 Decision 6.
/// </summary>
public class JobCustomField : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "JobCustomFieldJobIdCustomFieldId", columnIndex: 0, isUnique: true)]
    [Indexed(name: "JobCustomFieldJobIdDisplayOrder", columnIndex: 0, isUnique: true)]
    public Guid JobId { get; set; }

    [Required]
    [Indexed(name: "JobCustomFieldJobIdCustomFieldId", columnIndex: 1, isUnique: true)]
    public Guid CustomFieldId { get; set; }

    [Required]
    [Indexed(name: "JobCustomFieldJobIdDisplayOrder", columnIndex: 1, isUnique: true)]
    public int DisplayOrder { get; set; }

    /// <summary>null = inherit CustomField.IsRequired for this job's application form.</summary>
    public bool? IsRequiredOverride { get; set; }

    public virtual Job? Job { get; set; }

    public virtual CustomField? CustomField { get; set; }
}
