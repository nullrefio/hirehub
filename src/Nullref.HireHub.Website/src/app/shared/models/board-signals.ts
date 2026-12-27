import { BoardDueStateConstants } from '../../api/models/board-due-state-constants';
import { BoardStageTimeStateConstants } from '../../api/models/board-stage-time-state-constants';
import { CandidatePendingActionKindConstants } from '../../api/models/candidate-pending-action-kind-constants';
import { BoardSubmittalSignalModel } from '../../api/models/board-submittal-signal-model';
import { CredentialReadinessModel } from '../../api/models/credential-readiness-model';
import { OfferStatusConstants } from '../../api/models/offer-status-constants';

/** Matches BoardCardSignalsModel (GET /tickets/board/signals, Chunk 52a): everything a kanban
 * card shows beyond the ticket itself, one per ticket the board returns. Dates are ISO strings
 * (UTC). Nullable fields are null when the signal does not apply, and some are withheld by the
 * server for permission reasons (the scorecard tally, for one) -- render "nothing", never a
 * zero. There is deliberately no demographic field here or anywhere on a card. */
export interface BoardCardSignals {
  ticketId: string;
  daysInStage: number;
  targetDays?: number | null;
  stageTimeState: BoardStageTimeStateConstants;
  /** Chunk 60a, the SLA clock: when the ticket is due to leave its stage (entry time + target days, calendar days). Null for a stage with no target, an
   * on-hold stage and every closed stage. */
  dueAt?: string | null;
  /** OnTrack, DueSoon (under 24 hours) or Late; null exactly when dueAt is null. The card works the words out again from dueAt and the viewer's clock. */
  dueState?: BoardDueStateConstants | null;
  hasResume: boolean;
  isReferral: boolean;
  jobIsConfidential: boolean;
  jobShift?: string | null;
  jobSpecialty?: string | null;
  /** Chunk 52d: the job's colour, a palette key, or null. Used by the Specialty colour mode. */
  jobColor?: string | null;
  jobStartDate?: string | null;
  tags: string[];
  tagOverflowCount: number;
  noteCount: number;
  unreadMessageCount: number;
  otherActiveApplicationCount: number;
  hasLegalHold: boolean;
  automationFailed: boolean;
  requiredFieldsMissingCount: number;
  /** Chunk 52d: the company colour rule that colours this card (first match by order), or null. Only filled when the colour mode in
   * effect is Rules (the viewer's own choice is sent to the server as `colorMode`). */
  colorRuleId?: string | null;
  nextInterviewStart?: string | null;
  feedbackExpected?: number | null;
  feedbackSubmitted?: number | null;
  feedbackOverdue: boolean;
  feedbackRemindersSent: number;
  scorecardYesCount?: number | null;
  scorecardNoCount?: number | null;
  offerStatus?: OfferStatusConstants | null;
  offerStartDate?: string | null;
  slotOfferExpiresAt?: string | null;
  pendingCandidateAction?: CandidatePendingActionKindConstants | null;
  /** Chunk 52c: the ticket is marked blocked. The card keeps its stage-time bar: it shows both. */
  isBlocked: boolean;
  /** Why it is blocked; null exactly when isBlocked is false. Drives the top-priority pill. */
  blockedReason?: string | null;
  /** Chunk 53a: the placement's required-credential readiness (n of m ready, and what is missing). Null when the job requires nothing
   * (or the signal is not available): render no pill, never "0/0". */
  readiness?: CredentialReadinessModel | null;
  /** Chunk 58a: the newest submittal of this application (to whom, when, what the client said), or null when it was never sent to a client. Feeds the card's one-line "Sent to J. Ortiz · 3d". */
  latestSubmittal?: BoardSubmittalSignalModel | null;
  /** Chunk 67b: one message per active Do Not Return that matches this job's facility or client ("Do Not Return at St. Mary's (facility), set 2026-09-12."); empty when none. Staff only. */
  doNotReturn: string[];
}
