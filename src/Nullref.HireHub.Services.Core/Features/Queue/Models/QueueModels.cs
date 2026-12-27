using System.Diagnostics.CodeAnalysis;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Features.Queue.Models;

/// <summary>One queue and how many tickets are in it right now (Chunk 60b). The count is the length of <c>GET queues/{kind}</c> for the same <c>mine</c> and <c>clientId</c>, because both come from the same rule.</summary>
public class QueueCountModel : IModel
{
    [Required]
    public QueueKindConstants Kind { get; set; }

    [Required]
    public int Count { get; set; }
}

/// <summary>A saved view its owner pinned into the queues rail as a custom queue (Chunk 60b), with the number of tickets it holds.</summary>
public class PinnedQueueCountModel : IModel
{
    [Required]
    public Guid SavedViewId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public int Count { get; set; }
}

/// <summary>
/// Response of <c>GET queues/counts</c> (Chunk 60b): the live count of every fixed queue the caller may work, in the order they are shown, and of each saved view they pinned. A queue the caller cannot see is left out: Credentials expiring and Ending soon need
/// ViewCandidates tenant-wide (they are about the clinician's wallet and contract). Response-only.
/// </summary>
public class QueueCountsModel : IModel
{
    [Required]
    public DateTime GeneratedAt { get; set; }

    /// <summary>True when the counts are limited to the caller's own tickets (assigned to them, or on a job they run).</summary>
    [Required]
    public bool Mine { get; set; }

    [Required]
    public List<QueueCountModel> Items { get; set; } = [];

    [Required]
    public List<PinnedQueueCountModel> Pinned { get; set; } = [];
}

/// <summary>Filter and paging for <c>GET queues/{kind}</c> and <c>GET queues/views/{id}</c> (Chunk 60b). The order is always the due time, most urgent first, so there is no <c>Order</c>. Implements <see cref="IValidatableObject"/> directly, like the other list queries.</summary>
public class QueueListQueryModel : IValidatableObject
{
    /// <summary>Only tickets assigned to the caller or on a job they run (the same "mine" as My Desk).</summary>
    public bool? Mine { get; set; }

    /// <summary>Only tickets whose job is at this client's facilities.</summary>
    public Guid? ClientId { get; set; }

    /// <summary>1 based; below 1 means 1.</summary>
    public int PageNumber { get; set; } = 1;

    /// <summary>Rows per page, at most 200; below 1 means 25.</summary>
    public int PageSize { get; set; } = 25;

    [ExcludeFromCodeCoverage]
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => [];
}

/// <summary>
/// One row of a queue (Chunk 60b): the pipeline grid's row for the ticket (<see cref="Row"/>, the same shape and the same visibility rules as <c>GET tickets/grid</c>) plus why it is in the queue. <see cref="DueAt"/> is the moment the queue's rule makes it due
/// (null for a ticket with no clock, which sorts after the ones that have one), <see cref="DueState"/> is the 60a state of that moment and <see cref="Detail"/> is one plain sentence about the reason. No rate, document, number or file is ever in a row. Response-only.
/// </summary>
public class QueueItemModel : IModel
{
    [Required]
    public TicketGridRowModel Row { get; set; } = new();

    public DateTime? DueAt { get; set; }

    public BoardDueStateConstants? DueState { get; set; }

    [Required]
    public string Detail { get; set; } = string.Empty;
}
