/** Matches BulkActionResultModel (Nullref.HireHub.Services.Core) — the shared
 * partial-success result shape for both POST /tickets/bulk/move-stage and POST
 * /candidates/bulk/tag (TIER0-CHUNK14-SPEC.md §0 Decision 5, §4). The wire field is literally
 * `ticketId` even for the candidate-keyed bulk/tag action — confirmed directly by reading
 * BulkActionResultModel.cs: it's one shared result type reused across both bulk endpoints, not
 * a per-controller shape. See BulkActionResultWire below for the as-sent shape; TicketService/
 * CandidateService remap `ticketId` to `itemId` when unwrapping, so display code never
 * misrepresents a candidate id as a ticket id. */
export interface BulkActionResult {
  itemId: string;
  succeeded: boolean;
  error?: string | null;
}

/** The wire shape exactly as BulkActionResultModel serializes it — used only internally by
 * TicketService.bulkMoveStage / CandidateService.bulkTag to map into BulkActionResult above. */
export interface BulkActionResultWire {
  ticketId: string;
  succeeded: boolean;
  error?: string | null;
}

/** Matches CsvImportRowResultModel (POST /candidates/import response) — one CSV row's outcome.
 * RowNumber is 1-based counting the header row as row 1, so the first data row is row 2
 * (CsvImportRowResultModel's own doc comment, confirmed directly). Wrapped server-side in a
 * ListItemsModel ({ items: [...] }) like every other list-shaped result in this app; unwrapped
 * by CandidateService.importCsv. */
export interface CsvImportRowResult {
  rowNumber: number;
  succeeded: boolean;
  candidateId?: string | null;
  error?: string | null;
}
