using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A tenant's reason for calling a placement off (Chunk 67a): "Found another job", "Census low" and so on. A catalog seeded with seven defaults (IAssignmentCancellationReasonService.EnsureDefaults: at provisioning, in the
/// starter wizard's Reasons step and lazily for older tenants) and editable by the tenant afterwards. <see cref="DefaultCancelledBy"/> only pre-selects "who" in the dialog. A reason is retired
/// (<see cref="IsActive"/> = false), never deleted, so the history of past fall-offs keeps its labels. Write only through IAssignmentCancellationReasonService.
/// </summary>
public class AssignmentCancellationReason : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 200;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>Unique per tenant (case-insensitively checked by the service; unique index here).</summary>
    [Required]
    [MaxLength(MaxLengthValues.Name)]
    [Indexed(isUnique: true)]
    public string Name { get; set; } = string.Empty;

    /// <summary>Who usually calls it off for this reason; the dialog pre-selects it while "who" is still empty.</summary>
    public AssignmentCancelledByConstants? DefaultCancelledBy { get; set; }

    [Required]
    public bool IsActive { get; set; } = true;

    [Required]
    public int SortOrder { get; set; }
}
