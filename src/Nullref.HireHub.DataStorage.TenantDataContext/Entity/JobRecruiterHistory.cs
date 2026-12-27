namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// Effective-dated history of Job.RecruiterUserId (FEATURES.md §3.5 — "a req's recruiter...
/// change[s] over time. If you overwrite [it], historical reports silently rewrite themselves").
/// ValidTo == null means "the current row." Written by JobService.SetRecruiter, which also
/// updates Job.RecruiterUserId in the same SaveChanges — same cache-plus-log shape as
/// Ticket.CurrentStageId/TicketStageTransition. See TIER0-CHUNK4-SPEC.md §0/§5.
/// </summary>
public class JobRecruiterHistory : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "JobRecruiterHistoryJobIdValidFrom", columnIndex: 0)]
    public Guid JobId { get; set; }

    public Guid? RecruiterUserId { get; set; }

    [Required]
    [Indexed(name: "JobRecruiterHistoryJobIdValidFrom", columnIndex: 1)]
    public DateTime ValidFrom { get; set; }

    public DateTime? ValidTo { get; set; }

    public virtual Job? Job { get; set; }
}
