namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One interviewer/hiring-manager on one InterviewPanel — a real, deletable child row, not
/// append-only: removing or replacing a participant on an upcoming panel is exactly that, a
/// removal, the same reasoning JobRoleActor's own doc comment already gives for itself. On
/// InterviewSchedulingService.Update the whole set is replaced wholesale rather than diffed
/// (TIER0-CHUNK10-SPEC.md §6) — simpler and safer for a small collection.
/// </summary>
public class InterviewPanelParticipant : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "InterviewPanelParticipantInterviewPanelIdUserId", columnIndex: 0, isUnique: true)]
    public Guid InterviewPanelId { get; set; }

    [Required]
    [Indexed(name: "InterviewPanelParticipantInterviewPanelIdUserId", columnIndex: 1, isUnique: true)]
    public Guid UserId { get; set; }

    public virtual InterviewPanel? InterviewPanel { get; set; }
}
