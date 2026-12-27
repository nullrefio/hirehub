import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AddHotlistItemsModel } from '../../api/models/add-hotlist-items-model';
import { EmailHotlistModel } from '../../api/models/email-hotlist-model';
import { HotlistBulkResultModel } from '../../api/models/hotlist-bulk-result-model';
import { HotlistItemKindConstants } from '../../api/models/hotlist-item-kind-constants';
import { HotlistItemModelPaginatedResponseModel } from '../../api/models/hotlist-item-model-paginated-response-model';
import { HotlistItemModel } from '../../api/models/hotlist-item-model';
import { HotlistModel } from '../../api/models/hotlist-model';
import { HotlistMoveDirectionConstants } from '../../api/models/hotlist-move-direction-constants';
import { SaveHotlistModel } from '../../api/models/save-hotlist-model';

/** What `GET hotlists/{id}/items` takes (Chunk 59b). */
export interface HotlistItemQuery {
  kind?: HotlistItemKindConstants | null;
  search?: string | null;
  pageNumber?: number;
  pageSize?: number;
}

/**
 * Hotlists (Chunk 59b), hand-written like the other feature services; the shapes are the generated models. A hotlist is a named, ordered list of candidates, jobs and client contacts,
 * private to its owner or shared with the company. The server decides who may see a list and which entries (a confidential job, a candidate the caller may not view) show up in it.
 */
@Injectable({ providedIn: 'root' })
export class HotlistService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiBaseUrl}/hotlists`;

  /** GET /hotlists: the caller's own lists and the ones shared with the company. */
  list(): Observable<HotlistModel[]> {
    return this.http.get<{ items: HotlistModel[] }>(this.base).pipe(map((r) => r.items));
  }

  get(id: string): Observable<HotlistModel> {
    return this.http.get<HotlistModel>(`${this.base}/${id}`);
  }

  items(id: string, query: HotlistItemQuery = {}): Observable<HotlistItemModelPaginatedResponseModel> {
    let params = new HttpParams();
    if (query.kind) params = params.set('Kind', query.kind);
    if (query.search?.trim()) params = params.set('Search', query.search.trim());
    if (query.pageNumber) params = params.set('PageNumber', query.pageNumber);
    if (query.pageSize) params = params.set('PageSize', query.pageSize);
    return this.http.get<HotlistItemModelPaginatedResponseModel>(`${this.base}/${id}/items`, { params });
  }

  create(model: SaveHotlistModel): Observable<HotlistModel> {
    return this.http.post<HotlistModel>(this.base, model);
  }

  update(id: string, model: SaveHotlistModel): Observable<HotlistModel> {
    return this.http.put<HotlistModel>(`${this.base}/${id}`, model);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/${id}`);
  }

  /** POST /hotlists/{id}/items: one result per entry, so a partial success is shown line by line. */
  addItems(id: string, model: AddHotlistItemsModel): Observable<HotlistBulkResultModel> {
    return this.http.post<HotlistBulkResultModel>(`${this.base}/${id}/items`, model);
  }

  removeItems(id: string, itemIds: string[]): Observable<HotlistBulkResultModel> {
    return this.http.post<HotlistBulkResultModel>(`${this.base}/${id}/items/remove`, { itemIds });
  }

  moveItems(id: string, itemIds: string[], direction: HotlistMoveDirectionConstants): Observable<void> {
    return this.http.put<void>(`${this.base}/${id}/items/order`, { itemIds, direction });
  }

  /** POST /hotlists/{id}/email: sends an existing template to the chosen candidates (needs EditCandidates). */
  email(id: string, model: EmailHotlistModel): Observable<HotlistBulkResultModel> {
    return this.http.post<HotlistBulkResultModel>(`${this.base}/${id}/email`, model);
  }
}

export type { HotlistItemModel };
