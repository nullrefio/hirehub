import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { QueueCountsModel } from '../../api/models/queue-counts-model';
import { QueueItemModelPaginatedResponseModel } from '../../api/models/queue-item-model-paginated-response-model';
import { QueueKindConstants } from '../../api/models/queue-kind-constants';

/** What the queue endpoints take (Chunk 60b). `mine` keeps the viewer's own tickets; `clientId` one client's. */
export interface QueueQuery {
  mine?: boolean;
  clientId?: string | null;
  pageNumber?: number;
  pageSize?: number;
}

/**
 * The Queues page's calls (Chunk 60b), hand-written like the other list services; the shapes are the generated models. All three need the job-scoped ViewKanbanBoard gate and return only
 * the tickets the viewer may see. The order is always the earliest due time first, so there is no sort to send.
 */
@Injectable({ providedIn: 'root' })
export class QueueService {
  private readonly http = inject(HttpClient);

  private params(query: QueueQuery): HttpParams {
    let params = new HttpParams();
    if (query.mine) params = params.set('Mine', true);
    if (query.clientId) params = params.set('ClientId', query.clientId);
    if (query.pageNumber) params = params.set('PageNumber', query.pageNumber);
    if (query.pageSize) params = params.set('PageSize', query.pageSize);
    return params;
  }

  /** GET /queues/counts: the live count of every queue the viewer may work and of each saved view they pinned. */
  counts(query: Pick<QueueQuery, 'mine' | 'clientId'> = {}): Observable<QueueCountsModel> {
    let params = new HttpParams();
    if (query.mine) params = params.set('mine', true);
    if (query.clientId) params = params.set('clientId', query.clientId);
    return this.http.get<QueueCountsModel>(`${environment.apiBaseUrl}/queues/counts`, { params });
  }

  /** GET /queues/{kind}: a page of one queue, earliest due time first. */
  list(kind: QueueKindConstants, query: QueueQuery = {}): Observable<QueueItemModelPaginatedResponseModel> {
    return this.http.get<QueueItemModelPaginatedResponseModel>(`${environment.apiBaseUrl}/queues/${kind}`, { params: this.params(query) });
  }

  /** GET /queues/views/{id}: a page of a saved view the viewer pinned, in the same order. */
  listView(savedViewId: string, query: QueueQuery = {}): Observable<QueueItemModelPaginatedResponseModel> {
    return this.http.get<QueueItemModelPaginatedResponseModel>(`${environment.apiBaseUrl}/queues/views/${savedViewId}`, { params: this.params(query) });
  }
}
