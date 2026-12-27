import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { OutcomeReason, SaveOutcomeReasonPayload } from '../models/outcome-reason';
import { StageKindConstants } from '../../api/models/stage-kind-constants';

/** Real routes (OutcomeReasonController, TIER0-CHUNK9-SPEC.md §8), all
 * [HasPermission(ManageOutcomeReasons)]: GET/POST /outcome-reasons, GET/PUT/DELETE
 * /outcome-reasons/{id}. */
@Injectable({ providedIn: 'root' })
export class OutcomeReasonService {
  private readonly http = inject(HttpClient);

  /** GET /outcome-reasons, optionally filtered to one StageKind (Rejected or Withdrawn).
   * Wrapped server-side in a ListItemsModel ({ items: [...] }), unwrapped here to a plain
   * array, matching this app's other list-endpoint services. */
  list(stageKind?: StageKindConstants): Observable<OutcomeReason[]> {
    const params: Record<string, string> = {};
    if (stageKind !== undefined) params['stageKind'] = stageKind;
    return this.http
      .get<{ items: OutcomeReason[] }>(`${environment.apiBaseUrl}/outcome-reasons`, { params })
      .pipe(map((r) => r.items));
  }

  get(id: string): Observable<OutcomeReason> {
    return this.http.get<OutcomeReason>(`${environment.apiBaseUrl}/outcome-reasons/${id}`);
  }

  create(payload: SaveOutcomeReasonPayload): Observable<OutcomeReason> {
    return this.http.post<OutcomeReason>(`${environment.apiBaseUrl}/outcome-reasons`, payload);
  }

  update(id: string, payload: SaveOutcomeReasonPayload): Observable<OutcomeReason> {
    return this.http.put<OutcomeReason>(`${environment.apiBaseUrl}/outcome-reasons/${id}`, payload);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/outcome-reasons/${id}`);
  }
}
