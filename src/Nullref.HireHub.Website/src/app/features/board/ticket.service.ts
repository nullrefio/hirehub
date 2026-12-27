import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  BulkMoveStagePayload,
  CreateTicketPayload,
  GhostedTicket,
  PagedResult,
  PaginatedResult,
  SendTicketEmailPayload,
  Ticket,
  TicketEmail,
  TicketStageTransition,
  UpdateTicketPayload,
} from '../../shared/models/ticket';
import { TicketCompareModel } from '../../api/models/ticket-compare-model';
import { TicketGridRowModel } from '../../api/models/ticket-grid-row-model';
import { PatchTicketFieldsPayload, TicketGridQuery } from '../../shared/models/ticket-grid';
import { TicketDistanceModel } from '../../api/models/ticket-distance-model';
import { TicketCredentialChecklistModel } from '../../api/models/ticket-credential-checklist-model';
import { AvailableTransition } from '../../shared/models/workflow';
import { StageKindConstants } from '../../api/models/stage-kind-constants';
import { InterviewPanel, SaveInterviewPanelPayload } from '../../shared/models/interview-panel';
import {
  InterviewSlotOffer,
  SaveInterviewSlotOfferPayload,
} from '../../shared/models/interview-slot-offer';
import { BoardCardColorModeConstants } from '../../api/models/board-card-color-mode-constants';
import { SubmittalDetailsModel } from '../../api/models/submittal-details-model';
import { BoardColourSettings } from '../../shared/models/board-colour';
import { BoardCardSignals } from '../../shared/models/board-signals';
import { BulkActionResult, BulkActionResultWire } from '../../shared/models/bulk-action';
import {
  Offer,
  OfferLetterTemplateOption,
  PendingApprovalOffer,
  SaveOfferPayload,
} from '../../shared/models/offer';

/** Real routes (TicketController): GET /tickets/board (kanban data, unpaged), GET /tickets
 * (paged list, query = assignedTo/stageId/stageKind/page/pageSize), GET /tickets/{id},
 * POST /tickets, PUT /tickets/{id} (full-card edit — does NOT move stage),
 * DELETE /tickets/{id}, PATCH /tickets/{id}/stage (the dedicated kanban drag-and-drop
 * endpoint), GET /tickets/{id}/history, GET /tickets/{id}/available-transitions
 * (TIER0-CHUNK16-SPEC.md §7/§8), GET /tickets/{id}/emails and POST /tickets/{id}/emails
 * (TIER0-CHUNK9-SPEC.md §8). */
/** Chunk 57b: the client and / or facility the board is narrowed to (ids; `label` is only what the banner says). */
export interface BoardScope {
  clientId?: string | null;
  facilityId?: string | null;
  label?: string | null;
}

function scopeParams(scope: BoardScope | null | undefined): Record<string, string> {
  const params: Record<string, string> = {};
  if (scope?.clientId) params['clientId'] = scope.clientId;
  if (scope?.facilityId) params['facilityId'] = scope.facilityId;
  return params;
}

@Injectable({ providedIn: 'root' })
export class TicketService {
  private readonly http = inject(HttpClient);

  /** GET /tickets/board — every ticket, unpaged, for the kanban board. Wrapped
   * server-side in a ListItemsModel ({ items: [...] }) — confirmed directly against
   * swagger.json (TicketModelListItemsModel), same shape getGhosted()/getEmails() below
   * already unwrap. Previously un-unwrapped here: board.ts's rawTickets signal received
   * the raw { items, search, order } object instead of an array, breaking every
   * downstream .map()/.filter() call on the board — the most severe instance of this bug
   * class found in the app (2026-09-24 cross-cutting fix, see AGENTS.md/PROGRESS.md). */
  getBoard(savedViewId?: string | null, scope?: BoardScope | null): Observable<Ticket[]> {
    // Chunk 52e: a quick-filter chip's saved view narrows the board on the server (the viewer's own or a company-shared view, else 404).
    // Chunk 57b: a client or a facility (a link from the client page) narrows it too, ANDed with the view.
    const params: Record<string, string> = { ...(savedViewId ? { savedViewId } : {}), ...scopeParams(scope) };
    return this.http
      .get<{ items: Ticket[] }>(`${environment.apiBaseUrl}/tickets/board`, { params })
      .pipe(map((r) => r.items));
  }

  /** GET /tickets/compare (Chunk 63f) — two to four tickets of the same job as side-by-side columns. `ticketIds` is repeated. The server decides what the caller may see (rates, licence states, availability, scorecards). */
  compare(ticketIds: readonly string[]): Observable<TicketCompareModel> {
    let params = new HttpParams();
    for (const id of ticketIds) params = params.append('ticketIds', id);
    return this.http.get<TicketCompareModel>(`${environment.apiBaseUrl}/tickets/compare`, { params });
  }

  /** GET /tickets/grid (Chunk 59a) — one page of the pipeline grid: the same tickets the board shows for the same filters, flattened to rows
   * (client, facility, readiness, latest submittal, custom fields). Query names are the API's own PascalCase. */
  getGrid(query: TicketGridQuery): Observable<PaginatedResult<TicketGridRowModel>> {
    let params = new HttpParams();
    const set = (name: string, value: string | number | boolean | null | undefined) => {
      if (value !== null && value !== undefined && value !== '' && value !== false) params = params.set(name, String(value));
    };
    set('SavedViewId', query.savedViewId);
    set('ClientId', query.clientId);
    set('FacilityId', query.facilityId);
    set('PipelineId', query.pipelineId);
    for (const id of query.assigneeIds ?? []) params = params.append('AssigneeIds', id);
    set('Unassigned', query.unassigned);
    set('BlockedOnly', query.blockedOnly);
    set('FlaggedOnly', query.flaggedOnly);
    set('Chip', query.chip);
    set('ColorMode', query.colorMode);
    set('Search', query.search?.trim());
    set('Order', query.order);
    set('PageNumber', query.pageNumber);
    set('PageSize', query.pageSize);
    return this.http.get<PaginatedResult<TicketGridRowModel>>(`${environment.apiBaseUrl}/tickets/grid`, { params });
  }

  /** PATCH /tickets/{id}/fields (Chunk 59a) — the grid's inline edits: assignee, blocked reason and custom field values only. Never moves a stage. */
  patchFields(id: string, body: PatchTicketFieldsPayload): Observable<Ticket> {
    return this.http.patch<Ticket>(`${environment.apiBaseUrl}/tickets/${id}/fields`, body);
  }

  /** GET /tickets/board/signals (Chunk 52a) — one BoardCardSignals per ticket the board returns,
   * computed server-side in one batched read (stage time, interview, offer, feedback, unread,
   * flags). Wrapped in a ListItemsModel like getBoard(); joined to the tickets by ticketId in
   * BoardComponent. Callers must tolerate failure: the board renders without signals. */
  getBoardSignals(colorMode?: BoardCardColorModeConstants | null, savedViewId?: string | null, scope?: BoardScope | null): Observable<BoardCardSignals[]> {
    // Chunk 52d: the viewer's own colour choice, when it differs from the company's, so the server fills colorRuleId for Rules.
    // Chunk 52e: the same saved view the board was loaded with, so the signals describe exactly the tickets on it.
    const params: Record<string, string> = colorMode ? { colorMode } : {};
    if (savedViewId) params['savedViewId'] = savedViewId;
    Object.assign(params, scopeParams(scope));
    return this.http
      .get<{ items: BoardCardSignals[] }>(`${environment.apiBaseUrl}/tickets/board/signals`, { params })
      .pipe(map((r) => r.items));
  }

  /** GET /board/color-settings (Chunk 52d, ViewKanbanBoard) -- the company's card colour mode, pill layout and colour rules: what any board
   * viewer needs to colour and lay out cards (the admin endpoints that edit them need ManageCompanySettings). Callers must tolerate failure. */
  getBoardColourSettings(): Observable<BoardColourSettings> {
    return this.http.get<BoardColourSettings>(`${environment.apiBaseUrl}/board/color-settings`);
  }

  /** GET /tickets/ghosted — the "Ghosted candidates" worklist (Website/AGENTS.md Chunk 13
   * design notes). Wrapped server-side in a ListItemsModel ({ items: [...] }), same shape
   * Analytics/careers code elsewhere in this app already unwraps — flattened here so callers
   * get a plain array, matching getBoard()'s own contract. */
  getGhosted(): Observable<GhostedTicket[]> {
    return this.http
      .get<{ items: GhostedTicket[] }>(`${environment.apiBaseUrl}/tickets/ghosted`)
      .pipe(map((r) => r.items));
  }

  list(query?: {
    assignedTo?: string;
    stageId?: string;
    stageKind?: StageKindConstants;
    page?: number;
    pageSize?: number;
  }): Observable<PagedResult<Ticket>> {
    const params: Record<string, string> = {};
    if (query?.assignedTo) params['assignedTo'] = query.assignedTo;
    if (query?.stageId) params['stageId'] = query.stageId;
    if (query?.stageKind !== undefined) params['stageKind'] = String(query.stageKind);
    if (query?.page !== undefined) params['page'] = String(query.page);
    if (query?.pageSize !== undefined) params['pageSize'] = String(query.pageSize);
    return this.http.get<PagedResult<Ticket>>(`${environment.apiBaseUrl}/tickets`, { params });
  }

  get(id: string): Observable<Ticket> {
    return this.http.get<Ticket>(`${environment.apiBaseUrl}/tickets/${id}`);
  }

  create(payload: CreateTicketPayload): Observable<Ticket> {
    return this.http.post<Ticket>(`${environment.apiBaseUrl}/tickets`, payload);
  }

  /** PUT /tickets/{id} — full-card edit (title/assignment/custom fields). Never moves the
   * ticket between stages; use moveStage() for that. */
  update(id: string, payload: UpdateTicketPayload): Observable<Ticket> {
    return this.http.put<Ticket>(`${environment.apiBaseUrl}/tickets/${id}`, payload);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/tickets/${id}`);
  }

  /** PATCH /tickets/{id}/stage — body = MoveTicketStageModel { stageId, note?, outcomeReasonId? }.
   * The dedicated kanban drag-and-drop operation, and the only path that writes stage history.
   * outcomeReasonId is required server-side when the target stage's kind is Rejected, optional
   * for Withdrawn, and must be omitted for every other target kind (TIER0-CHUNK9-SPEC.md §8). */
  moveStage(id: string, stageId: string, note?: string, outcomeReasonId?: string, submittal?: SubmittalDetailsModel): Observable<Ticket> {
    const body: { stageId: string; note?: string; outcomeReasonId?: string; submittal?: SubmittalDetailsModel } = { stageId, note };
    if (outcomeReasonId !== undefined) body.outcomeReasonId = outcomeReasonId;
    // Chunk 58a: for a move into a Submitted-to-client stage, who it goes to, a note and (with ViewRates) the rates; ignored by the server for any other target.
    if (submittal !== undefined) body.submittal = submittal;
    return this.http.patch<Ticket>(`${environment.apiBaseUrl}/tickets/${id}/stage`, body);
  }

  /** POST /tickets/{id}/block (Chunk 52c) -- marks the card blocked with a reason (3 to 280
   * characters; EditCandidates). Resolves to the updated ticket. It does not stop a move, and the
   * flag stays through one. */
  block(id: string, reason: string): Observable<Ticket> {
    return this.http.post<Ticket>(`${environment.apiBaseUrl}/tickets/${id}/block`, { reason });
  }

  /** DELETE /tickets/{id}/block (Chunk 52c) -- clears the blocked flag; resolves to the updated ticket. */
  unblock(id: string): Observable<Ticket> {
    return this.http.delete<Ticket>(`${environment.apiBaseUrl}/tickets/${id}/block`);
  }

  /** GET /tickets/{id}/credential-readiness (Chunk 53a) -- the full checklist behind the card's n/m pill: every required credential for the
   * job with its state for this candidate, nice-to-haves included. 404 when the ticket is not visible to the viewer. */
  getCredentialReadiness(ticketId: string): Observable<TicketCredentialChecklistModel> {
    return this.http.get<TicketCredentialChecklistModel>(`${environment.apiBaseUrl}/tickets/${ticketId}/credential-readiness`);
  }

  /** GET /tickets/{id}/distance (Chunk 68a, ViewCandidates) -- how far the candidate lives from the job's facility, or why that is not known. */
  distance(ticketId: string): Observable<TicketDistanceModel> {
    return this.http.get<TicketDistanceModel>(`${environment.apiBaseUrl}/tickets/${ticketId}/distance`);
  }

  /** GET /tickets/{id}/available-transitions — every stage the ticket could reach other than
   * its current one (TicketController.AvailableTransitionsPath, TIER0-CHUNK16-SPEC.md §7/§8),
   * each with isAvailable/disabledReasons reflecting whether a configured TransitionRule
   * (Condition-phase) currently blocks it — a stage is never omitted just because it's
   * currently blocked (GetAvailableTransitions's own "never let a reachable stage disappear
   * silently" contract). Wrapped server-side in a ListItemsModel, same unwrap pattern as
   * history()/getEmails()/getGhosted() above. */
  getAvailableTransitions(ticketId: string): Observable<AvailableTransition[]> {
    return this.http
      .get<{ items: AvailableTransition[] }>(
        `${environment.apiBaseUrl}/tickets/${ticketId}/available-transitions`,
      )
      .pipe(map((r) => r.items));
  }

  /** GET /tickets/{id}/history — the append-only stage log, oldest first. Wrapped
   * server-side in a ListItemsModel, same unwrap pattern as getGhosted()/getEmails() —
   * previously un-unwrapped (see getBoard()'s own doc comment above). */
  history(id: string): Observable<TicketStageTransition[]> {
    return this.http
      .get<{ items: TicketStageTransition[] }>(`${environment.apiBaseUrl}/tickets/${id}/history`)
      .pipe(map((r) => r.items));
  }

  /** GET /tickets/{id}/emails — every email sent from this ticket, oldest first. Wrapped
   * server-side in a ListItemsModel, same unwrap pattern as getGhosted(). */
  getEmails(id: string): Observable<TicketEmail[]> {
    return this.http
      .get<{ items: TicketEmail[] }>(`${environment.apiBaseUrl}/tickets/${id}/emails`)
      .pipe(map((r) => r.items));
  }

  /** POST /tickets/{id}/emails — sends a candidate-facing email from this ticket, either from a
   * template (emailTemplateId set, subject/body ignored) or ad hoc (subject + body required,
   * still token-validated server-side) and records it. */
  sendEmail(id: string, payload: SendTicketEmailPayload): Observable<TicketEmail> {
    return this.http.post<TicketEmail>(`${environment.apiBaseUrl}/tickets/${id}/emails`, payload);
  }

  /** GET /tickets/{id}/interview-panels — every InterviewPanel on this ticket, oldest first
   * (TIER0-CHUNK10-SPEC.md §7). Wrapped server-side in a ListItemsModel, same unwrap pattern as
   * getEmails()/getGhosted(). */
  getInterviewPanels(id: string): Observable<InterviewPanel[]> {
    return this.http
      .get<{ items: InterviewPanel[] }>(`${environment.apiBaseUrl}/tickets/${id}/interview-panels`)
      .pipe(map((r) => r.items));
  }

  /** POST /tickets/{id}/interview-panels — directly schedules an InterviewPanel on this ticket
   * (TIER0-CHUNK10-SPEC.md §0 Decision 9). Plain [HasPermission(EditCandidates)], not
   * [HasJobPermission], same known gap sendEmail() above already documents for this controller:
   * a job-scoped-only caller without tenant-wide EditCandidates can't schedule yet. */
  scheduleInterviewPanel(id: string, payload: SaveInterviewPanelPayload): Observable<InterviewPanel> {
    return this.http.post<InterviewPanel>(
      `${environment.apiBaseUrl}/tickets/${id}/interview-panels`,
      payload,
    );
  }

  /** POST /tickets/{id}/interview-panels/{panelId}/cancel — sets the panel's Status to
   * Cancelled. Same known EditCandidates-only gap as scheduleInterviewPanel() above. */
  cancelInterviewPanel(id: string, panelId: string): Observable<InterviewPanel> {
    return this.http.post<InterviewPanel>(
      `${environment.apiBaseUrl}/tickets/${id}/interview-panels/${panelId}/cancel`,
      {},
    );
  }

  /** PUT /tickets/{id}/interview-panels/{panelId} — reschedules an existing InterviewPanel
   * (body is the bare SaveInterviewPanelModel, not wrapped). Same known EditCandidates-only gap
   * as scheduleInterviewPanel() above. */
  updateInterviewPanel(
    id: string,
    panelId: string,
    payload: SaveInterviewPanelPayload,
  ): Observable<InterviewPanel> {
    return this.http.put<InterviewPanel>(
      `${environment.apiBaseUrl}/tickets/${id}/interview-panels/${panelId}`,
      payload,
    );
  }

  /** GET /tickets/{id}/interview-slot-offers — every InterviewSlotOffer on this ticket,
   * newest-expiry-first (server OrderByDescending(ExpiresAt)). Wrapped server-side in a
   * ListItemsModel, same unwrap pattern as getInterviewPanels()/getEmails()/getGhosted(). */
  getInterviewSlotOffers(id: string): Observable<InterviewSlotOffer[]> {
    return this.http
      .get<{ items: InterviewSlotOffer[] }>(
        `${environment.apiBaseUrl}/tickets/${id}/interview-slot-offers`,
      )
      .pipe(map((r) => r.items));
  }

  /** POST /tickets/{id}/interview-slot-offers — creates a self-scheduling InterviewSlotOffer
   * on this ticket (TIER0-CHUNK10-SPEC.md §0 Decision 9). Same known EditCandidates-only gap as
   * scheduleInterviewPanel() above. */
  createInterviewSlotOffer(
    id: string,
    payload: SaveInterviewSlotOfferPayload,
  ): Observable<InterviewSlotOffer> {
    return this.http.post<InterviewSlotOffer>(
      `${environment.apiBaseUrl}/tickets/${id}/interview-slot-offers`,
      payload,
    );
  }

  /** POST /tickets/{id}/interview-slot-offers/{offerId}/cancel — sets the offer's Status to
   * Cancelled. Same known EditCandidates-only gap as scheduleInterviewPanel() above. */
  cancelInterviewSlotOffer(id: string, offerId: string): Observable<InterviewSlotOffer> {
    return this.http.post<InterviewSlotOffer>(
      `${environment.apiBaseUrl}/tickets/${id}/interview-slot-offers/${offerId}/cancel`,
      {},
    );
  }

  /** POST /tickets/bulk/move-stage -- body = BulkMoveStageModel (TIER0-CHUNK14-SPEC.md
   * §0 Decisions 3-6, Chunk 14 Part B). [HasPermissionSkipValidate] server-side --
   * per-ticket authorization happens inside TicketService.BulkMoveStage itself, not
   * checked client-side, so a caller can always reach this call and must inspect the
   * per-item results to learn what actually happened. Partial-success, never
   * all-or-nothing (Decision 5): ALWAYS read every item's succeeded/error, never assume
   * the whole batch succeeded just because the HTTP call itself returned 200 -- see
   * board.ts's bulk-select action bar, which renders every item's outcome rather than a
   * single collapsed toast. Response is wrapped server-side in a ListItemsModel
   * ({ items: [...] }), same unwrap pattern as getEmails()/getGhosted(); each item's wire
   * field is `ticketId` (BulkActionResultModel's own shared shape, reused by
   * CandidateService.bulkTag too), remapped here to `itemId` -- see
   * shared/models/bulk-action.ts's own doc comment for why. */
  bulkMoveStage(payload: BulkMoveStagePayload): Observable<BulkActionResult[]> {
    return this.http
      .post<{ items: BulkActionResultWire[] }>(
        `${environment.apiBaseUrl}/tickets/bulk/move-stage`,
        payload,
      )
      .pipe(
        map((r) =>
          r.items.map((item) => ({
            itemId: item.ticketId,
            succeeded: item.succeeded,
            error: item.error,
          })),
        ),
      );
  }

  // --- Offers (TIER0-CHUNK11B-SPEC.md §7 -- ExtendOffer gates the offer lifecycle up to
  // candidate response; ApproveOffer gates only the approval/reject step, Decision 5/11's
  // separation of duties) ---

  /** GET /tickets/{id}/offers -- every Offer on this ticket, newest first. Wrapped
   * server-side in a ListItemsModel, same unwrap pattern as getInterviewSlotOffers()/
   * getEmails()/getGhosted() above. Gated on ViewCandidates server-side (via
   * HasJobPermission), not ExtendOffer -- anyone who can see the ticket can see its offers;
   * compensationAmount/compensationCurrency come back null for a caller without
   * ViewCompensation (masked, not "not entered"). */
  getOffers(id: string): Observable<Offer[]> {
    return this.http
      .get<{ items: Offer[] }>(`${environment.apiBaseUrl}/tickets/${id}/offers`)
      .pipe(map((r) => r.items));
  }

  /** POST /tickets/{id}/offers -- creates a Draft offer on this ticket. ExtendOffer-gated. */
  createOffer(id: string, payload: SaveOfferPayload): Observable<Offer> {
    return this.http.post<Offer>(`${environment.apiBaseUrl}/tickets/${id}/offers`, payload);
  }

  /** PUT /tickets/{id}/offers/{offerId} -- only succeeds server-side while the offer is
   * still Draft. ExtendOffer-gated. */
  updateOffer(id: string, offerId: string, payload: SaveOfferPayload): Observable<Offer> {
    return this.http.put<Offer>(
      `${environment.apiBaseUrl}/tickets/${id}/offers/${offerId}`,
      payload,
    );
  }

  /** POST /tickets/{id}/offers/{offerId}/submit -- Draft -> PendingApproval. No body.
   * ExtendOffer-gated. */
  submitOfferForApproval(id: string, offerId: string): Observable<Offer> {
    return this.http.post<Offer>(
      `${environment.apiBaseUrl}/tickets/${id}/offers/${offerId}/submit`,
      {},
    );
  }

  /** POST /tickets/{id}/offers/{offerId}/approve -- PendingApproval -> Approved. No body.
   * ApproveOffer-gated. Can 400 for separation-of-duties (the approver submitted a
   * scorecard on this ticket) -- surfaced verbatim via extractServerErrorMessage by the
   * caller, not predicted client-side. */
  approveOffer(id: string, offerId: string): Observable<Offer> {
    return this.http.post<Offer>(
      `${environment.apiBaseUrl}/tickets/${id}/offers/${offerId}/approve`,
      {},
    );
  }

  /** POST /tickets/{id}/offers/{offerId}/reject -- PendingApproval -> Rejected (terminal --
   * no resubmit; a new offer must be created instead). ApproveOffer-gated. */
  rejectOffer(id: string, offerId: string, rejectionReason: string): Observable<Offer> {
    return this.http.post<Offer>(
      `${environment.apiBaseUrl}/tickets/${id}/offers/${offerId}/reject`,
      { offerId, rejectionReason },
    );
  }

  /** POST /tickets/{id}/offers/{offerId}/extend -- Approved -> Extended (freezes a
   * rendered letter + issues a candidate token). No body. ExtendOffer-gated. 400s if the
   * offer has no offerLetterTemplateId set -- surfaced verbatim, not predicted
   * client-side. */
  extendOffer(id: string, offerId: string): Observable<Offer> {
    return this.http.post<Offer>(
      `${environment.apiBaseUrl}/tickets/${id}/offers/${offerId}/extend`,
      {},
    );
  }

  /** POST /tickets/{id}/offers/{offerId}/rescind -- Extended -> Rescinded (terminal).
   * ExtendOffer-gated. */
  rescindOffer(id: string, offerId: string, rescindedReason: string): Observable<Offer> {
    return this.http.post<Offer>(
      `${environment.apiBaseUrl}/tickets/${id}/offers/${offerId}/rescind`,
      { offerId, rescindedReason },
    );
  }

  /** GET /tickets/pending-approval-offers -- the tenant-wide offer-approvals queue, every
   * currently-PendingApproval offer across every job the caller can see. Wrapped
   * server-side in a ListItemsModel, same unwrap pattern as getGhosted()/getOffers() above.
   * Server orders this oldest-submitted-first (FIFO queue order) -- kept as-is, never
   * re-sorted here. ApproveOffer-gated. */
  getPendingApprovalOffers(): Observable<PendingApprovalOffer[]> {
    return this.http
      .get<{ items: PendingApprovalOffer[] }>(
        `${environment.apiBaseUrl}/tickets/pending-approval-offers`,
      )
      .pipe(map((r) => r.items));
  }

  /** GET /offer-letter-templates -- OfferLetterTemplateController's own route, not nested
   * under a ticket. Minimal picker shape only (id/name) -- a full hand-rolled
   * offer-letter-template model/service is being built separately in parallel, this is not
   * that. Wrapped server-side in a ListItemsModel, same unwrap pattern as getOffers() above.
   * ExtendOffer-gated server-side -- only call this when the caller holds that permission. */
  getOfferLetterTemplateOptions(): Observable<OfferLetterTemplateOption[]> {
    return this.http
      .get<{ items: OfferLetterTemplateOption[] }>(
        `${environment.apiBaseUrl}/offer-letter-templates`,
      )
      .pipe(map((r) => r.items.map((t) => ({ id: t.id, name: t.name }))));
  }
}
