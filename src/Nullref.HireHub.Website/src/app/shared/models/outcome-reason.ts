import { StageKindConstants } from '../../api/models/stage-kind-constants';

/** Matches OutcomeReasonModel (Nullref.HireHub.Services.Core.Features.Email.Models,
 * TIER0-CHUNK9-SPEC.md §8). StageKind is restricted server-side to Rejected or Withdrawn —
 * Hired and every other StageKindConstants member is deliberately excluded (spec §0 Decision 1). */
export interface OutcomeReason {
  id: string;
  name: string;
  stageKind: StageKindConstants;
  defaultEmailTemplateId?: string | null;
}

/** Body for POST /outcome-reasons and PUT /outcome-reasons/{id} — full replace on update, same
 * as every other Save/Update model in this app. */
export interface SaveOutcomeReasonPayload {
  name: string;
  stageKind: StageKindConstants;
  defaultEmailTemplateId?: string | null;
}
