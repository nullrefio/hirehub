import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { OfferDeclineReason, SaveOfferDeclineReasonPayload } from '../models/offer-decline-reason';

/** Real routes (OfferDeclineReasonController, TIER0-CHUNK11B-SPEC.md §7), all
 * [HasPermission(ExtendOffer)]: GET/POST /offer-decline-reasons, GET/PUT/DELETE
 * /offer-decline-reasons/{id}. */
@Injectable({ providedIn: 'root' })
export class OfferDeclineReasonService {
  private readonly http = inject(HttpClient);

  /** GET /offer-decline-reasons. Wrapped server-side in a ListItemsModel ({ items: [...] }),
   * unwrapped here to a plain array, matching this app's other list-endpoint services. No
   * stageKind (or any other) filter param — this catalog has nothing to filter by. */
  list(): Observable<OfferDeclineReason[]> {
    return this.http
      .get<{ items: OfferDeclineReason[] }>(`${environment.apiBaseUrl}/offer-decline-reasons`)
      .pipe(map((r) => r.items));
  }

  get(id: string): Observable<OfferDeclineReason> {
    return this.http.get<OfferDeclineReason>(`${environment.apiBaseUrl}/offer-decline-reasons/${id}`);
  }

  create(payload: SaveOfferDeclineReasonPayload): Observable<OfferDeclineReason> {
    return this.http.post<OfferDeclineReason>(`${environment.apiBaseUrl}/offer-decline-reasons`, payload);
  }

  update(id: string, payload: SaveOfferDeclineReasonPayload): Observable<OfferDeclineReason> {
    return this.http.put<OfferDeclineReason>(`${environment.apiBaseUrl}/offer-decline-reasons/${id}`, payload);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/offer-decline-reasons/${id}`);
  }
}
