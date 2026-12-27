using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A point in a Job's lifecycle. Append-only, same contract as TicketStageTransition.
///
/// The reason this exists: time-to-fill is measured from requisition <b>approval</b>, not from
/// posting and not from row creation. Without an approval timestamp captured when it happens,
/// the headline recruiting metric is simply wrong, and no later work recovers it.
/// </summary>
public class JobEvent : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Note = 1000;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "JobEventJobIdOccurredAt", columnIndex: 0)]
    public Guid JobId { get; set; }

    [Required]
    public JobEventTypeConstants EventType { get; set; }

    [Required]
    [Indexed(name: "JobEventJobIdOccurredAt", columnIndex: 1)]
    public DateTime OccurredAt { get; set; }

    public Guid? ActorUserId { get; set; }

    [MaxLength(MaxLengthValues.Note)]
    public string? Note { get; set; }

    public virtual Job? Job { get; set; }
}
