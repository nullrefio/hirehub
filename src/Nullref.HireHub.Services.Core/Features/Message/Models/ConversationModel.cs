using Nullref.HireHub.Infrastructure.Attributes;

namespace Nullref.HireHub.Services.Core.Features.Message.Models;

/// <summary>Which kind of account a messaging party is. Serialized as its name, like every enum in
/// this API. Unknown is a party whose account no longer resolves (a deleted recruiter, a candidate
/// with no remaining Candidate row).</summary>
public enum MessagePartyTypeConstants
{
    Unknown = 0,
    Staff = 1,
    Candidate = 2,
}

/// <summary>One person in a conversation, flattened for display (response-only). Built per caller:
/// <see cref="IsSelf"/>, <see cref="IsArchived"/> and <see cref="LastReadTimestamp"/> are the
/// participant's own state, and <see cref="Email"/> is only ever the caller's own address.</summary>
public class ConversationParticipantModel : IModel
{
    [Required]
    public Guid PartyId { get; set; }

    [Required]
    public MessagePartyTypeConstants PartyType { get; set; }

    /// <summary>Recruiter or candidate full name; "Deleted account" for a recruiter that no longer
    /// resolves, "Former candidate" for a candidate party with no Candidate row.</summary>
    [Required]
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>The caller's own email on their own participant row; null for everyone else.</summary>
    public string? Email { get; set; }

    /// <summary>Staff view only, on the candidate participant: the Candidate record of the
    /// conversation's ticket, so the recruiter UI can link to the profile. Null for candidate
    /// callers and when the ticket no longer resolves.</summary>
    public Guid? CandidateId { get; set; }

    [Required]
    public bool IsSelf { get; set; }

    [Required]
    public bool IsArchived { get; set; }

    public DateTime? LastReadTimestamp { get; set; }
}

/// <summary>One row of the inbox (response-only).</summary>
public class ConversationListModel : IModel
{
    [Required]
    public Guid ConversationId { get; set; }

    /// <summary>The candidacy this thread is about.</summary>
    public Guid? TicketId { get; set; }

    /// <summary>Current title of the ticket's job; null when the ticket no longer resolves.</summary>
    public string? JobTitle { get; set; }

    [Required]
    public string Subject { get; set; } = string.Empty;

    [Required]
    public DateTime LastMessageTimestamp { get; set; }

    public string? LastMessagePreview { get; set; }

    /// <summary>Other people's live messages newer than the caller's LastReadTimestamp.</summary>
    [Required]
    public int UnreadCount { get; set; }

    /// <summary>The caller's own archive flag.</summary>
    [Required]
    public bool IsArchived { get; set; }

    [Required]
    public List<ConversationParticipantModel> Participants { get; set; } = [];
}

/// <summary>A whole thread (response-only): the header plus its live messages, oldest first.</summary>
public class ConversationModel : IModel
{
    [Required]
    public Guid ConversationId { get; set; }

    public Guid? TicketId { get; set; }

    public string? JobTitle { get; set; }

    [Required]
    public string Subject { get; set; } = string.Empty;

    [Required]
    public DateTime LastMessageTimestamp { get; set; }

    public string? LastMessagePreview { get; set; }

    /// <summary>The caller's own archive flag.</summary>
    [Required]
    public bool IsArchived { get; set; }

    [Required]
    public List<ConversationParticipantModel> Participants { get; set; } = [];

    [Required]
    public List<MessageModel> Messages { get; set; } = [];
}

public class MessageModel : IModel
{
    [Required]
    public Guid MessageId { get; set; }

    [Required]
    public Guid ConversationId { get; set; }

    [Required]
    public Guid SenderPartyId { get; set; }

    [Required]
    public string SenderDisplayName { get; set; } = string.Empty;

    [Required]
    public string Body { get; set; } = string.Empty;

    [Required]
    public DateTime SentTimestamp { get; set; }

    [Required]
    public bool IsMine { get; set; }

    /// <summary>True when the caller wrote it (only the author can delete a message).</summary>
    [Required]
    public bool CanDelete { get; set; }
}

public class UnreadCountModel : IModel
{
    /// <summary>Unread messages across the caller's non-archived conversations.</summary>
    [Required]
    public int Count { get; set; }
}

/// <summary>Start a conversation about a ticket. The recipient is never named by the client: a
/// recruiter writes to the ticket's candidate, a candidate to the ticket's recruiter. If the caller
/// already has a conversation with that person about this ticket, the body is posted into it
/// instead and that conversation is returned.</summary>
public class CreateConversationModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid TicketId { get; set; }

    /// <summary>Defaults to the ticket's job title.</summary>
    [AutoTrim]
    [MaxLength(300)]
    public string? Subject { get; set; }

    [Required]
    [AutoTrim]
    [MinLength(1)]
    [MaxLength(10000)]
    public string Body { get; set; } = string.Empty;
}

public class CreateMessageModel : AbstractValidatableModel, IModel
{
    [Required]
    [AutoTrim]
    [MinLength(1)]
    [MaxLength(10000)]
    public string Body { get; set; } = string.Empty;
}
