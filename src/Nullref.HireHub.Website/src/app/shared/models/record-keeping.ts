import { LegalHoldScopeConstants } from '../../api/models/legal-hold-scope-constants';
import { RecordClassConstants } from '../../api/models/record-class-constants';

/**
 * Mirrors LegalHoldModel/OpenLegalHoldModel/RetentionPolicyModel/SetRetentionPolicyModel/
 * ComparablePositionModel (Nullref.HireHub.Services.Core.Features.RecordKeeping.Models,
 * TIER0-CHUNK21-SPEC.md), member-for-member -- confirmed directly against the real generated
 * api/models/legal-hold-model.ts / open-legal-hold-model.ts / retention-policy-model.ts /
 * set-retention-policy-model.ts / comparable-position-model.ts before writing this file, not
 * assumed. LegalHoldScopeConstants/RecordClassConstants are imported directly from api/models/
 * rather than redeclared -- the same precedented exception to "feature code never imports api/"
 * that shared/models/pipeline.ts's StageKindConstants and shared/models/automation.ts's own
 * enum imports already establish for this app.
 *
 * RecordClassConstants ships exactly one member this chunk (TicketApplicationRecord) -- no
 * record-class picker UI exists anywhere in this app's consuming components; every call site
 * hardcodes RecordClassConstants.TicketApplicationRecord. A future chunk adding a second member
 * would extend the UI then, not now.
 */

/** Mirrors LegalHoldModel -- the shape OpenHold/CloseHold/ListHolds return. */
export interface LegalHold {
  id: string;
  scope: LegalHoldScopeConstants;
  scopeId: string;
  matterRef: string;
  openedAt: string;
  openedByUserId: string;
  closedAt?: string | null;
  closedByUserId?: string | null;
}

/** Body for POST /record-keeping/legal-holds. Mirrors OpenLegalHoldModel field-for-field. */
export interface OpenHoldPayload {
  scope: LegalHoldScopeConstants;
  scopeId: string;
  matterRef: string;
}

/** Mirrors RetentionPolicyModel -- the shape SetRetentionPolicy/GetCurrentRetentionPolicy/
 * GetRetentionPolicyHistory return. A `null` GetCurrentRetentionPolicy response is a real,
 * valid state (no policy set yet for this record class) -- see
 * RecordKeepingService.getCurrentRetentionPolicy()'s own doc comment. */
export interface RetentionPolicy {
  id: string;
  recordClass: RecordClassConstants;
  durationDays: number;
  basis: string;
  jurisdiction?: string | null;
  validFrom: string;
  validTo?: string | null;
  setByUserId: string;
}

/** Body for POST /record-keeping/retention-policies. Mirrors SetRetentionPolicyModel
 * field-for-field. Closes whatever row is currently open for RecordClass and opens a new one
 * (RecordKeepingService.SetRetentionPolicy, the real backend service) -- never an in-place edit
 * of an existing row, which is why the admin screen's own form reads as "replace the current
 * policy", not "edit it". */
export interface SetRetentionPolicyPayload {
  recordClass: RecordClassConstants;
  durationDays: number;
  basis: string;
  jurisdiction?: string | null;
}

/** Mirrors ComparablePositionModel -- one candidate's stage-as-of-date vs. stage-now
 * comparison, the shape GetComparablePositions returns. Read-only; no create/update payload
 * exists for this type. */
export interface ComparablePosition {
  candidateId: string;
  candidateDisplayName: string;
  ticketId: string;
  stageIdAsOfDate: string;
  stageNameAsOfDate: string;
  currentStageId: string;
  currentStageName: string;
}
