import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AssignmentModel } from '../../api/models/assignment-model';
import { AssignmentTimelineModel } from '../../api/models/assignment-timeline-model';
import { CancelAssignmentModel } from '../../api/models/cancel-assignment-model';
import { CreateAssignmentModel } from '../../api/models/create-assignment-model';
import { EndingSoonModel } from '../../api/models/ending-soon-model';
import { EndAssignmentEarlyModel } from '../../api/models/end-assignment-early-model';
import { ExtendAssignmentModel } from '../../api/models/extend-assignment-model';
import { RecordRedeployOutcomeModel } from '../../api/models/record-redeploy-outcome-model';
import { RedeployOutcomeModel } from '../../api/models/redeploy-outcome-model';
import { RedeployResultModel } from '../../api/models/redeploy-result-model';
import { TicketAssignmentModel } from '../../api/models/ticket-assignment-model';
import { UpdateAssignmentModel } from '../../api/models/update-assignment-model';

/**
 * The assignment record (Chunk 54a), hand-written like the board's TicketService. Reads need ViewCandidates, every change EditCandidates; the shapes are the generated models.
 * The server strips pay and bill rates and the margin from every answer unless the caller holds ViewRates (`canViewRates` says which), and refuses (403) a write that carries a rate
 * without it, so this client never has to hide anything itself.
 */
@Injectable({ providedIn: 'root' })
export class AssignmentService {
  private readonly http = inject(HttpClient);

  private ticketUrl(ticketId: string, rest = ''): string {
    return `${environment.apiBaseUrl}/tickets/${ticketId}/assignment${rest}`;
  }

  /** The ticket's assignment, if any, with whether the caller may record one and what to pre-fill it with. */
  get(ticketId: string): Observable<TicketAssignmentModel> {
    return this.http.get<TicketAssignmentModel>(this.ticketUrl(ticketId));
  }

  /** Records an assignment by hand for a Hired ticket (409 when one exists, 422 `not_hired`). */
  create(ticketId: string, model: CreateAssignmentModel): Observable<AssignmentModel> {
    return this.http.post<AssignmentModel>(this.ticketUrl(ticketId), model);
  }

  /** Edits the details and start date; the end date only moves through extend / end early. */
  update(ticketId: string, model: UpdateAssignmentModel): Observable<AssignmentModel> {
    return this.http.put<AssignmentModel>(this.ticketUrl(ticketId), model);
  }

  /** Forward only: 422 `extend_not_forward` for a date that is not later than the current end. */
  extend(ticketId: string, model: ExtendAssignmentModel): Observable<AssignmentModel> {
    return this.http.post<AssignmentModel>(this.ticketUrl(ticketId, '/extend'), model);
  }

  /** A started assignment ends on `lastDay` for a reason; it becomes read-only. */
  endEarly(ticketId: string, model: EndAssignmentEarlyModel): Observable<AssignmentModel> {
    return this.http.post<AssignmentModel>(this.ticketUrl(ticketId, '/end-early'), model);
  }

  /** Only while the assignment has not started. */
  cancel(ticketId: string, model: CancelAssignmentModel): Observable<AssignmentModel> {
    return this.http.post<AssignmentModel>(this.ticketUrl(ticketId, '/cancel'), model);
  }

  /** The candidate's assignments, newest first, limited to jobs the viewer may see. Wrapped server-side in a ListItemsModel and flattened here. */
  listForCandidate(candidateId: string): Observable<AssignmentModel[]> {
    return this.http
      .get<{ items: AssignmentModel[] }>(`${environment.apiBaseUrl}/candidates/${candidateId}/assignments`)
      .pipe(map((r) => r.items));
  }

  /**
   * The assignment timeline (Chunk 54b): a row per clinician, a bar per assignment that touches `from`..`to` (at most 18 months; 422 `window_too_large`), and the markers on each bar.
   * Needs ViewCandidates; never carries a rate. `recruiterUserId` and `facility` narrow the answer.
   */
  timeline(query: { from?: string | null; to?: string | null; recruiterUserId?: string | null; facility?: string | null; clientId?: string | null } = {}): Observable<AssignmentTimelineModel> {
    let params = new HttpParams();
    if (query.from) params = params.set('from', query.from);
    if (query.to) params = params.set('to', query.to);
    if (query.recruiterUserId) params = params.set('recruiterUserId', query.recruiterUserId);
    if (query.facility) params = params.set('facility', query.facility);
    if (query.clientId) params = params.set('clientId', query.clientId);
    return this.http.get<AssignmentTimelineModel>(`${environment.apiBaseUrl}/assignments/timeline`, { params });
  }

  /**
   * The ending-soon queue (Chunk 54c): Active assignments whose last day falls in the next `days` (1 to 90, 28 by default; 422 `invalid_days`), soonest first, each with the best three open
   * jobs that fit the clinician and why, and the newest outcome logged. Needs ViewCandidates; never carries a rate or anything demographic. The mobile Today screen can call the same endpoint later.
   */
  endingSoon(days = 28, clientId?: string | null): Observable<EndingSoonModel> {
    let params = new HttpParams().set('days', days);
    // Chunk 57b: only the assignments at one client's facilities (a link from the client page).
    if (clientId) params = params.set('clientId', clientId);
    return this.http.get<EndingSoonModel>(`${environment.apiBaseUrl}/assignments/ending-soon`, { params });
  }

  /** One-click "Add to pipeline" (needs EditCandidates): creates the ticket with source "Redeployment", or returns the one the clinician already has for the job (`created: false`). */
  redeploy(assignmentId: string, jobId: string): Observable<RedeployResultModel> {
    return this.http.post<RedeployResultModel>(`${environment.apiBaseUrl}/assignments/${assignmentId}/redeploy`, { jobId });
  }

  /** Logs what came of asking the clinician what is next (needs EditCandidates). "Extending" only logs; the extend dialog does the extending. */
  recordOutcome(assignmentId: string, model: RecordRedeployOutcomeModel): Observable<RedeployOutcomeModel> {
    return this.http.post<RedeployOutcomeModel>(`${environment.apiBaseUrl}/assignments/${assignmentId}/redeploy-outcome`, model);
  }
}
