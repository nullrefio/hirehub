namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A recruiter &lt;-&gt; candidate thread about one candidacy (Ticket). Has no from/to columns: the
/// people in it are its <see cref="ParticipantList"/> rows and each message names only its sender.
/// <see cref="LastMessageTimestamp"/> and <see cref="LastMessagePreview"/> are denormalised so the
/// inbox renders without reading the message table; every write that adds or deletes a message
/// keeps them current. <see cref="TicketId"/> is a bare Guid, not a foreign key (Ticket has a
/// soft-delete query filter and its purge is an explicit list in RetentionPurgeService, which
/// removes a purged ticket's conversations too).
/// </summary>
public class Conversation : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Subject = 300;
        public const int LastMessagePreview = 200;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>The candidacy this thread is about. Null is reserved for a future thread that is
    /// not tied to a ticket; every thread created today has one.</summary>
    [Indexed]
    public Guid? TicketId { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.Subject)]
    public string Subject { get; set; } = string.Empty;

    [Required]
    [Indexed]
    public DateTime LastMessageTimestamp { get; set; }

    [MaxLength(MaxLengthValues.LastMessagePreview)]
    public string? LastMessagePreview { get; set; }

    public virtual List<ConversationParticipant> ParticipantList { get; set; } = [];

    public virtual List<Message> MessageList { get; set; } = [];
}
