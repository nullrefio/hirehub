import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { SavedView } from '../models/saved-view';

@Injectable({ providedIn: 'root' })
export class SavedViewService {
  private readonly http = inject(HttpClient);

  /** GET /saved-views?subject=TicketBoard: the caller's own views plus every company-shared one, unwrapped from `{ items }`. */
  listBoardViews(): Observable<SavedView[]> {
    return this.http
      .get<{ items: SavedView[] }>(`${environment.apiBaseUrl}/saved-views`, { params: { subject: 'TicketBoard' } })
      .pipe(map((r) => r.items));
  }

  /** PUT /saved-views/{id}/grid-state (Chunk 59a, owner only): remembers the grid's columns and sort on the view. Returns the updated view. */
  saveGridState(id: string, state: { columns: string[] | null; sort: string | null }): Observable<SavedView> {
    return this.http.put<SavedView>(`${environment.apiBaseUrl}/saved-views/${id}/grid-state`, state);
  }

  /** PUT /saved-views/{id}/queue-pin (Chunk 60b, owner only): pins the view into the Queues page's rail as a custom queue, or unpins it. 422 `queue_pin_limit` beyond ten. Returns the updated view. */
  saveQueuePin(id: string, pinned: boolean): Observable<SavedView> {
    return this.http.put<SavedView>(`${environment.apiBaseUrl}/saved-views/${id}/queue-pin`, { pinned });
  }
}
