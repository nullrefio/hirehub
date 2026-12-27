namespace Nullref.HireHub.Services.Core;

/// <summary>One item's outcome from a partial-success bulk action (TIER0-CHUNK14-SPEC.md §0
/// Decision 5) — shared by TicketService.BulkMoveStage and CandidateService.BulkTag, the two
/// bulk-shaped endpoints this chunk adds, rather than one near-identical result type per
/// controller. TicketId names the batch item's id regardless of resource kind (a Ticket for
/// BulkMoveStage, a Candidate for BulkTag) — the spec's own sketch (§4) names the field this way;
/// CsvImportRowResultModel is the separate, RowNumber-keyed shape CSV import uses instead.</summary>
public class BulkActionResultModel : AbstractValidatableModel, IModel
{
    public Guid TicketId { get; set; }
    public bool Succeeded { get; set; }
    public string? Error { get; set; }
}
