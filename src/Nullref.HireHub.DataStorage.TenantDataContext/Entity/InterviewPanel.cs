using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One confirmed interview time block for a Ticket, with a child collection of participant
/// interviewers (TIER0-CHUNK10-SPEC.md §0 Decision 1) — the schedulable unit is this one row,
/// not one row per interviewer, so rescheduling a multi-interviewer loop is a single Update
/// touching a single row (Lever's Panel-as-object model, per FEATURES.md's own instruction).
///
/// Exactly two states, Scheduled/Cancelled (Decision 2) — mutable, unlike TicketStageTransition's
/// append-only history: a reschedule is an Update on this same row, never a new row. Cancelling
/// sets Status = Cancelled; the row is never hard-deleted, so cancelled/rescheduled history stays
/// inspectable.
/// </summary>
public class InterviewPanel : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Location = 500;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed]
    public Guid TicketId { get; set; }

    [Required]
    public InterviewPanelStatusConstants Status { get; set; } = InterviewPanelStatusConstants.Scheduled;

    [Required]
    public DateTime ScheduledStart { get; set; }

    [Required]
    public DateTime ScheduledEnd { get; set; }

    /// <summary>Free text — a physical address or a video-call link. No rich mechanism, no real
    /// caller for one yet (same restraint TIER0-CHUNK9-SPEC.md Decision 5 used for
    /// EmailTemplate.Body).</summary>
    [MaxLength(MaxLengthValues.Location)]
    public string? Location { get; set; }

    /// <summary>Staff-only internal notes about the panel — never shown to the candidate.</summary>
    [MaxLengthUnbounded]
    public string? Notes { get; set; }

    /// <summary>Set only when this panel was produced by a candidate accepting a self-scheduling
    /// offer (Decision 4/10); null for a panel staff scheduled directly.</summary>
    public Guid? InterviewSlotOfferId { get; set; }

    public virtual Ticket? Ticket { get; set; }

    public virtual InterviewSlotOffer? InterviewSlotOffer { get; set; }

    public virtual ICollection<InterviewPanelParticipant> Participants { get; set; } = new List<InterviewPanelParticipant>();
}
