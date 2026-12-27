import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { SubmittalDetailsModel } from '../../api/models/submittal-details-model';
import { SubmittalDuplicateCheckModel } from '../../api/models/submittal-duplicate-check-model';
import { SubmittalListItemModelPaginatedResponseModel } from '../../api/models/submittal-list-item-model-paginated-response-model';
import { SubmittalModel } from '../../api/models/submittal-model';
import { SubmittalStatusConstants } from '../../api/models/submittal-status-constants';
import { TicketSubmittalsModel } from '../../api/models/ticket-submittals-model';
import { UpdateSubmittalStatusModel } from '../../api/models/update-submittal-status-model';

/** What `GET submittals` takes (Chunk 58b). `from` is inclusive and `to` exclusive, both ISO date-times. */
export interface SubmittalListQuery {
  mine?: boolean;
  awaiting?: boolean;
  noReply?: boolean;
  status?: SubmittalStatusConstants | null;
  clientId?: string | null;
  from?: string | null;
  to?: string | null;
  search?: string | null;
  pageNumber?: number;
  pageSize?: number;
}

/**
 * Submittals (Chunk 58a), hand-written like the board's TicketService; the shapes are the generated models. A submittal is a candidate sent to a client contact for a job. Reading needs ViewCandidates,
 * recording one and writing the client's answer need MoveTicketStage. The server returns the presented rates only to a caller who holds ViewRates (`canViewRates` says which) and refuses (403
 * `view_rates_required`) a write that carries one without it.
 */
@Injectable({ providedIn: 'root' })
export class SubmittalService {
  private readonly http = inject(HttpClient);

  /** GET /submittals (Chunk 58b): a page of submittals across jobs, with the "No reply" flag. Limited to the tickets the caller may see on the board. Never carries a rate. */
  list(query: SubmittalListQuery = {}): Observable<SubmittalListItemModelPaginatedResponseModel> {
    let params = new HttpParams();
    if (query.mine) params = params.set('Mine', true);
    if (query.awaiting) params = params.set('Awaiting', true);
    if (query.noReply) params = params.set('NoReply', true);
    if (query.status) params = params.set('Status', query.status);
    if (query.clientId) params = params.set('ClientId', query.clientId);
    if (query.from) params = params.set('From', query.from);
    if (query.to) params = params.set('To', query.to);
    if (query.search?.trim()) params = params.set('Search', query.search.trim());
    if (query.pageNumber) params = params.set('PageNumber', query.pageNumber);
    if (query.pageSize) params = params.set('PageSize', query.pageSize);
    return this.http.get<SubmittalListItemModelPaginatedResponseModel>(`${environment.apiBaseUrl}/submittals`, { params });
  }

  private url(ticketId: string, rest = ''): string {
    return `${environment.apiBaseUrl}/tickets/${ticketId}/submittals${rest}`;
  }

  /** The ticket's submittals, newest first, with the job's facility and client and the contact to pre-select. A ticket with none is a 200 with no items. */
  get(ticketId: string): Observable<TicketSubmittalsModel> {
    return this.http.get<TicketSubmittalsModel>(this.url(ticketId));
  }

  /**
   * GET tickets/{id}/submittals/duplicates (Chunk 58c): has this candidate (or another record with the same email) already been submitted to the job's client inside the company's ownership window?
   * Each item carries the sentence to show; `isBlocked` says the company refuses it. Needs ViewCandidates; 404 for a ticket the caller may not see.
   */
  duplicates(ticketId: string): Observable<SubmittalDuplicateCheckModel> {
    return this.http.get<SubmittalDuplicateCheckModel>(this.url(ticketId, '/duplicates'));
  }

  /** Records a submittal by hand. 422 `contact_not_found` / `contact_inactive` / `contact_not_at_client` for a bad contact. */
  create(ticketId: string, model: SubmittalDetailsModel): Observable<SubmittalModel> {
    return this.http.post<SubmittalModel>(this.url(ticketId), model);
  }

  /** Records what the client said: the new status and an optional note. */
  updateStatus(ticketId: string, submittalId: string, model: UpdateSubmittalStatusModel): Observable<SubmittalModel> {
    return this.http.put<SubmittalModel>(this.url(ticketId, `/${submittalId}/status`), model);
  }
}
