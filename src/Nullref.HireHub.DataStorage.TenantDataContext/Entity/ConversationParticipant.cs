namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One party's membership of one conversation, and that party's private state in it: when they
/// last read it (unread = other people's live messages newer than this) and whether they archived
/// it. Both are per participant, so archiving or reading never affects the other side.
/// <see cref="LastNotifiedTimestamp"/> throttles the "you have a new message" email to the
/// candidate to one per conversation per window.
/// </summary>
public class ConversationParticipant : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>Covered by the unique (ConversationId, PartyId) index declared fluently in
    /// ConversationParticipantConfiguration, so no separate [Indexed] here.</summary>
    [Required]
    public Guid ConversationId { get; set; }

    /// <summary>The inbox seek: "every conversation this party is in".</summary>
    [Required]
    [Indexed]
    public Guid PartyId { get; set; }

    public DateTime? LastReadTimestamp { get; set; }

    [Required]
    public bool IsArchived { get; set; }

    /// <summary>When this participant was last emailed about a new message; null if never.</summary>
    public DateTime? LastNotifiedTimestamp { get; set; }

    public virtual Conversation? Conversation { get; set; }

    public virtual Party? Party { get; set; }
}
