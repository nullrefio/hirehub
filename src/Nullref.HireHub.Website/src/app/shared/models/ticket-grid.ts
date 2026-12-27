import { TicketGridChipConstants } from '../../api/models/ticket-grid-chip-constants';
import { BoardCardColorModeConstants } from '../../api/models/board-card-color-mode-constants';

/** What GET /tickets/grid takes (Chunk 59a): the board's own filters, run on the server, plus paging and the sort (`column` or `column:asc|desc`). */
export interface TicketGridQuery {
  savedViewId?: string | null;
  clientId?: string | null;
  facilityId?: string | null;
  pipelineId?: string | null;
  assigneeIds?: string[];
  unassigned?: boolean;
  blockedOnly?: boolean;
  flaggedOnly?: boolean;
  chip?: TicketGridChipConstants | null;
  colorMode?: BoardCardColorModeConstants | null;
  search?: string | null;
  order?: string | null;
  pageNumber?: number;
  pageSize?: number;
}

/** Body of PATCH /tickets/{id}/fields: only the allow-listed inline-editable fields. */
export interface PatchTicketFieldsPayload {
  assignedToUserId?: string | null;
  clearAssignee?: boolean;
  /** Blank clears the block; otherwise 3 to 280 characters. */
  blockedReason?: string | null;
  customFieldValues?: Record<string, string | null>;
}
