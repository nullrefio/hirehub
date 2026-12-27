/** Matches TicketModel (Nullref.HireHub.Services.Core.Features.Ticket.Models).
 * There is no free-text candidate/job name on the ticket itself — CandidateId/JobId are
 * foreign keys resolved client-side via TicketLookupService for display (see board.ts /
 * ticket-detail.ts). integrityFlagged/integrityFlagReason confirmed directly against the real
 * generated api/models/ticket-model.ts (TIER0-CHUNK22-SPEC.md) before adding them here, not
 * assumed — set once, at creation, only by the anonymous public-application path; never touched
 * by staff-facing ticket creation/edit (see kanban-card.html's badge, board.ts's showFlaggedOnly
 * filter). */
export interface Ticket {
  id: string;
  title: string;
  candidateId: string;
  jobId: string;
  /** The board column — a PipelineStage id, not an enum value. */
  currentStageId: string;
  /** ISO timestamp. Card ageing is measured from this against the stage's targetDays. */
  currentStageEnteredAt: string;
  assignedToUserId?: string | null;
  /** Custom field values keyed by CustomField id. */
  customFieldValues?: Record<string, string | null>;
  /** True when the anonymous public-application path's soft heuristics (velocity/duplicate
   * signals) flagged this application at creation. Informational only — never auto-hidden,
   * auto-rejected, or otherwise treated as invalid (Chunk 22 Decision 9). */
  integrityFlagged: boolean;
  /** Human-readable reason, e.g. "5 applications from this IP address in the last 60 minutes."
   * Present when integrityFlagged is true; the badge shows this as its tooltip/detail text. */
  integrityFlagReason?: string | null;
  /** Where the application came from: "Career Site" for the public apply, the integration client's source label
   * (optionally " / {sub-source}") for an application a job board submitted through the IntegrationApi. Null for a
   * card a recruiter created and for cards that predate the column. Read-only. */
  source?: string | null;
  /** Set only for an application an integration client submitted (Chunk 46e). Read-only. */
  integrationClientId?: string | null;
  integrationClientName?: string | null;
  /** What that client's own application form collected. Shown read-only as "Submitted via {client}". */
  externalSubmission?: TicketExternalSubmission | null;
  /** Chunk 52c: why the card is blocked; null or absent means it is not blocked. Set by POST
   * /tickets/{id}/block, cleared by DELETE. A stage move leaves it as it is. */
  blockedReason?: string | null;
  /** ISO timestamp of when it was marked blocked. */
  blockedAt?: string | null;
  blockedByUserId?: string | null;
}

/** Matches TicketExternalSubmissionModel (Chunk 46e). */
export interface TicketExternalSubmission {
  coverLetter?: string | null;
  supplementalAnswers: TicketExternalAnswer[];
  /** ISO timestamp: when the candidate submitted it on the client's site. */
  submittedAt: string;
}

/** One question and answer from the integration client's own form. */
export interface TicketExternalAnswer {
  question: string;
  answer: string;
}

/** Body for POST /tickets. */
export interface CreateTicketPayload {
  title: string;
  candidateId: string;
  jobId: string;
  assignedToUserId?: string | null;
  customFieldValues?: Record<string, string | null>;
}

/** Body for PUT /tickets/{id} — full-card edit; does NOT move the ticket between stages. */
export interface UpdateTicketPayload {
  title: string;
  assignedToUserId?: string | null;
  customFieldValues?: Record<string, string | null>;
}

/** One row of a ticket's stage history (GET /tickets/{id}/history). */
export interface TicketStageTransition {
  id: string;
  fromStageId?: string | null;
  fromStageName?: string | null;
  toStageId: string;
  toStageName: string;
  occurredAt: string;
  actorUserId?: string | null;
  /** True for a synthetic row written because the stage was jumped over. */
  wasSkipped: boolean;
  isAutomated: boolean;
  note?: string | null;
}

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}

/** Real shape returned by any endpoint whose controller action returns
 * PaginatedResponseModel<T> (Nullref.Common.ModelBases.Models -- CONVENTIONS.md Amendment A10),
 * confirmed against swagger.json's CandidateModelPaginatedResponseModel for GET /candidates.
 * NOT the same shape as PagedResult<T> above (items/totalCount/page/pageSize) -- that interface
 * predates A10 and does not match what GET /candidates (or GET /tickets, which returns the
 * identically-shaped TicketModelPaginatedResponseModel) actually sends on the wire today. Left
 * PagedResult<T> and its existing consumers (ticket.service.ts's list(), board.ts) unchanged
 * here since fixing those is a separate, out-of-scope piece of work with its own blast radius;
 * flagged in PROGRESS.md/Website/AGENTS.md for whoever picks that up. This interface is used by
 * shared/services/candidate.service.ts's list()/listAll(), the only place migrated to the real
 * shape so far. */
export interface PaginatedResult<T> {
  items: T[];
  totalItems: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
}

/** Matches GhostedTicketModel (GET /tickets/ghosted). One row of the "Ghosted candidates"
 * worklist (Website/AGENTS.md Chunk 13 design notes) — candidate/job/stage already resolved
 * server-side, unlike Ticket above. */
export interface GhostedTicket {
  ticketId: string;
  candidateId: string;
  candidateDisplayName: string;
  jobId: string;
  jobTitle: string;
  stageId: string;
  stageName: string;
  daysSinceEnteredStage: number;
}

/** Matches TicketEmailModel (GET/POST /tickets/{id}/emails, TIER0-CHUNK9-SPEC.md §8) — one
 * candidate-facing email sent from a ticket, either rendered from an EmailTemplate or ad hoc. */
export interface TicketEmail {
  id: string;
  ticketId: string;
  emailTemplateId?: string | null;
  toEmail: string;
  subject: string;
  body: string;
  sentByUserId: string;
  /** ISO timestamp. */
  sentAt: string;
}

/** Body for POST /tickets/bulk/move-stage (TIER0-CHUNK14-SPEC.md §0/§4, Chunk 14 Part
 * B). Covers both bulk stage move AND bulk reject-with-template (an optional
 * emailTemplateId additionally emails that template to every successfully-moved ticket's
 * candidate in the same call) -- see board.ts's bulk-select action bar. outcomeReasonId is
 * required server-side when toStageId's stage kind is Rejected, optional for Withdrawn, and
 * must be omitted for every other target kind, same rule moveStage() above already
 * documents for the single-ticket case. */
export interface BulkMoveStagePayload {
  ticketIds: string[];
  toStageId: string;
  outcomeReasonId?: string;
  emailTemplateId?: string;
}

/** Body for POST /tickets/{id}/emails — mutually exclusive: either set emailTemplateId (subject
 * and body are ignored server-side and rendered from the template) or leave it unset and supply
 * both subject and body (still validated against the same four-token allow-list). */
export interface SendTicketEmailPayload {
  emailTemplateId?: string;
  subject?: string;
  body?: string;
}
