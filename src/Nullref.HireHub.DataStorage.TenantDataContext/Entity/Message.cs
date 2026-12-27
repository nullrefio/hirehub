namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One message in a conversation. Deleting is a soft delete by its author only
/// (<see cref="IsDeleted"/>); rows are never removed except by RetentionPurgeService with their
/// ticket.
/// </summary>
public class Message : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        /// <summary>API cap only; the column is unbounded text.</summary>
        public const int Body = 10000;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>Leading column of the "thread in order" composite index.</summary>
    [Required]
    [Indexed(name: "MessageConversationIdSentTimestamp", columnIndex: 0)]
    public Guid ConversationId { get; set; }

    [Required]
    [Indexed]
    public Guid SenderPartyId { get; set; }

    [Required]
    [MaxLengthUnbounded]
    public string Body { get; set; } = string.Empty;

    [Required]
    [Indexed(name: "MessageConversationIdSentTimestamp", columnIndex: 1)]
    public DateTime SentTimestamp { get; set; }

    [Required]
    public bool IsDeleted { get; set; }

    public virtual Conversation? Conversation { get; set; }

    public virtual Party? SenderParty { get; set; }
}
