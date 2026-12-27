namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One candidate-facing email actually sent from a Ticket (TIER0-CHUNK9-SPEC.md §0 Decisions
/// 7-9) — <b>append-only: never updated, never deleted</b>, same discipline
/// TicketStageTransition/JobEvent/AuditEntry/CandidateNote already established. This row, not
/// IEmailSender's return value, is the source of truth for "was this actually sent" — the
/// placeholder LoggingEmailSender cannot meaningfully fail in a way worth modelling yet.
/// </summary>
public class TicketEmail : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int ToEmail = 300;
        public const int Subject = 300;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "TicketEmailTicketIdSentAt", columnIndex: 0)]
    public Guid TicketId { get; set; }

    /// <summary>Which template this was rendered from, if any — null for a one-off ad-hoc send
    /// (ad-hoc Subject/Body still passes the same token allow-list check).</summary>
    public Guid? EmailTemplateId { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.ToEmail)]
    public string ToEmail { get; set; } = string.Empty;

    [Required]
    [MaxLength(MaxLengthValues.Subject)]
    public string Subject { get; set; } = string.Empty;

    [Required]
    [MaxLengthUnbounded]
    public string Body { get; set; } = string.Empty;

    /// <summary>Who sent it. Bare Guid, no FK — same reasoning TicketStageTransition.ActorUserId
    /// and CandidateNote.AuthorUserId already use.</summary>
    [Required]
    public Guid SentByUserId { get; set; }

    [Required]
    [Indexed(name: "TicketEmailTicketIdSentAt", columnIndex: 1)]
    public DateTime SentAt { get; set; }

    public virtual Ticket? Ticket { get; set; }

    public virtual EmailTemplate? EmailTemplate { get; set; }
}
