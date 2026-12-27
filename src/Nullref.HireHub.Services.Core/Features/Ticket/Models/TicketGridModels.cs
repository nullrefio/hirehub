using System.Diagnostics.CodeAnalysis;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Models;

namespace Nullref.HireHub.Services.Core.Features.Ticket.Models;

/// <summary>
/// Filter, sort and paging for <c>GET tickets/grid</c> (Chunk 59a): the board's rows as a table. <c>SavedViewId</c>, <c>ClientId</c> and <c>FacilityId</c> narrow the tickets exactly as they narrow the board and its card signals
/// (the viewer's own or a company-shared view, else 404); the other filters are the board's own quick filters, applied on the server so a page is a page of what is shown. They are all ANDed. <c>Search</c> (inherited) matches the candidate's name,
/// the job title, the facility and the client, case-insensitively. <c>Order</c> (inherited) is "{column}" or "{column}:desc" for a sortable grid column; empty means longest in stage first. Implements <see cref="IValidatableObject"/> directly, like
/// <c>TicketListQueryModel</c>.
/// </summary>
public class TicketGridQueryModel : PagingCriteriaModel, IValidatableObject
{
    public Guid? SavedViewId { get; set; }

    /// <summary>Only tickets whose job is at this client.</summary>
    public Guid? ClientId { get; set; }

    /// <summary>Only tickets whose job is at this facility.</summary>
    public Guid? FacilityId { get; set; }

    /// <summary>Only tickets whose job runs on this pipeline (the board's pipeline tab).</summary>
    public Guid? PipelineId { get; set; }

    /// <summary>Only tickets assigned to one of these users (the board's avatar filter); combined with <see cref="Unassigned"/> by OR.</summary>
    public List<Guid>? AssigneeIds { get; set; }

    /// <summary>Also (or only, with no <see cref="AssigneeIds"/>) the tickets nobody is assigned to.</summary>
    public bool? Unassigned { get; set; }

    /// <summary>Only cards marked blocked.</summary>
    public bool? BlockedOnly { get; set; }

    /// <summary>Only tickets the application-integrity check flagged.</summary>
    public bool? FlaggedOnly { get; set; }

    /// <summary>One of the board's four built-in quick filters. Past target, Waiting on me and Feedback due are decided from the card signals, so the server reads the signals of every ticket that passes the other filters before it pages.</summary>
    public TicketGridChipConstants? Chip { get; set; }

    /// <summary>The viewer's colour mode (as <c>GET tickets/board/signals?colorMode=</c>): only Rules makes the server evaluate the company colour rules for the rows.</summary>
    public BoardCardColorModeConstants? ColorMode { get; set; }

    [ExcludeFromCodeCoverage]
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => [];
}

/// <summary>
/// One row of the pipeline grid (Chunk 59a): the ticket, its candidate, job, client and facility flattened, plus the board's card signals (stage time, readiness n/m, latest submittal, colour rule) for the same ticket. Response-only.
/// Candidate-level facts the viewer may not see (<see cref="AvailableFrom"/>, <see cref="LicenceStates"/>) are sent as null or empty, decided on the server; no rate, document, number or file is ever in a row.
/// </summary>
public class TicketGridRowModel : IModel
{
    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public string Title { get; set; } = string.Empty;

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string CandidateName { get; set; } = string.Empty;

    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    public Guid? ClientId { get; set; }

    public string? ClientName { get; set; }

    public Guid? FacilityId { get; set; }

    /// <summary>The facility's name; for a job that only has the old free-text facility, that text.</summary>
    public string? FacilityName { get; set; }

    [Required]
    public Guid PipelineId { get; set; }

    [Required]
    public Guid StageId { get; set; }

    [Required]
    public string StageName { get; set; } = string.Empty;

    [Required]
    public StageKindConstants StageKind { get; set; }

    [Required]
    public DateTime CurrentStageEnteredAt { get; set; }

    public Guid? AssignedToUserId { get; set; }

    public string? AssignedToName { get; set; }

    /// <summary>Why the card is blocked; null when it is not.</summary>
    public string? BlockedReason { get; set; }

    [Required]
    public bool IntegrityFlagged { get; set; }

    public Guid? IntegrationClientId { get; set; }

    public string? IntegrationClientName { get; set; }

    public string? Source { get; set; }

    /// <summary>When the ticket was last changed (an edit, a move, a block): the ticket row's modified time.</summary>
    [Required]
    public DateTime LastActivityAt { get; set; }

    /// <summary>Custom field values by field id; a confidential field's value is left out for a caller without ViewConfidentialFields.</summary>
    [Required]
    public Dictionary<Guid, string?> CustomFieldValues { get; set; } = [];

    /// <summary>The first day the candidate says they can start: the start of the earliest availability window that has not ended (today when one is under way). Null when they have none, or when the caller does not hold ViewCandidates tenant-wide.</summary>
    public DateOnly? AvailableFrom { get; set; }

    /// <summary>The states the candidate holds a Valid, verified licence for today (upper-case codes, sorted). Empty when there are none, or when the caller does not hold ViewCandidates tenant-wide.</summary>
    [Required]
    public List<string> LicenceStates { get; set; } = [];

    /// <summary>The same signals the board card shows for this ticket: stage time, readiness (n of m), latest submittal, flags and, when the colour mode is Rules, the colour rule.</summary>
    public BoardCardSignalsModel? Signals { get; set; }
}

/// <summary>
/// Body of <c>PATCH tickets/{id}/fields</c> (Chunk 59a): the few ticket fields the grid edits in place. Only fields that are present change, and nothing else can be sent: the stage goes through <c>PATCH tickets/{id}/stage</c> (so the workflow rules run), the
/// title and everything on the candidate have their own endpoints. At least one field is required.
/// </summary>
public class PatchTicketFieldsModel : AbstractValidatableModel, IModel
{
    /// <summary>The user the ticket is assigned to. Omit to leave the assignee as it is.</summary>
    public Guid? AssignedToUserId { get; set; }

    /// <summary>True makes the ticket unassigned (and ignores <see cref="AssignedToUserId"/>).</summary>
    public bool? ClearAssignee { get; set; }

    /// <summary>Why the card is stuck, 3 to 280 characters after trimming. Omit to leave it as it is; an empty or blank string clears the block.</summary>
    public string? BlockedReason { get; set; }

    /// <summary>Custom field values by field id: a partial update (a field that is not listed keeps its value, an empty value clears it), like <c>PUT tickets/{id}</c>. A confidential field is ignored for a caller without ViewConfidentialFields.</summary>
    public Dictionary<Guid, string?>? CustomFieldValues { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        var hasAssignee = ClearAssignee == true || AssignedToUserId != null;
        if (!hasAssignee && BlockedReason == null && (CustomFieldValues == null || CustomFieldValues.Count == 0))
            yield return new ValidationResult("Send at least one field to change.", [nameof(AssignedToUserId), nameof(BlockedReason), nameof(CustomFieldValues)]);

        if (AssignedToUserId == Guid.Empty)
            yield return new ValidationResult("AssignedToUserId must be a user id.", [nameof(AssignedToUserId)]);

        var reason = BlockedReason?.Trim();
        if (!string.IsNullOrEmpty(reason) && (reason.Length < BlockTicketModel.MinReasonLength || reason.Length > BlockTicketModel.MaxReasonLength))
            yield return new ValidationResult($"BlockedReason must be {BlockTicketModel.MinReasonLength} to {BlockTicketModel.MaxReasonLength} characters.", [nameof(BlockedReason)]);
    }
}
