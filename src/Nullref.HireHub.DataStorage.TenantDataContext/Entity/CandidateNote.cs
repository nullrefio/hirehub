using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A free-text note attached to a Candidate (TIER0-CHUNK8-SPEC.md §0 Decision 11) —
/// <b>append-only: never updated, never deleted</b>, same discipline TicketStageTransition/
/// JobEvent/AuditEntry already established. CreatedTimestamp (inherited from
/// AuditableEntityBase) doubles as the note's own timestamp; no separate column needed.
///
/// Attaches to the Candidate, not to a specific Ticket (Decision 12) — a candidate can be on
/// multiple tickets (one per job), and a note like "great communicator, prefers remote" is
/// almost always about the person, not the requisition.
///
/// This is deliberately NOT the full "Comments, @mentions, attachments, watchers" collaboration
/// system FEATURES.md §4's table lists as its own, separate, not-yet-scheduled row: no @mention
/// parsing, no threading/replies, no file attachments, no watcher/notification mechanism.
/// </summary>
public class CandidateNote : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    public Guid CandidateId { get; set; }

    /// <summary>Who wrote it. Bare Guid, no FK — same reasoning TicketStageTransition.ActorUserId
    /// and JobRoleActor.UserId already use.</summary>
    [Required]
    public Guid AuthorUserId { get; set; }

    [Required]
    [MaxLengthUnbounded]
    public string Body { get; set; } = string.Empty;

    /// <summary>What this row is (MOBILE-APP-PLAN.md section 7.1): a note, or a logged call, text or email. The one table is both the notes and the
    /// contact log, so no parallel table is needed. Rows that predate the column are <see cref="CandidateNoteKindConstants.Note"/>.</summary>
    [Required]
    public CandidateNoteKindConstants Kind { get; set; } = CandidateNoteKindConstants.Note;

    /// <summary>How a logged contact went; null on a plain note.</summary>
    public CandidateContactOutcomeConstants? Outcome { get; set; }

    /// <summary>How long a logged call lasted, in seconds, when known; null otherwise.</summary>
    public int? DurationSeconds { get; set; }

    public virtual Candidate? Candidate { get; set; }
}
