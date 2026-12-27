import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { RecruiterTargetMetricConstants } from '../../../api/models/recruiter-target-metric-constants';
import { RecruiterTargetModel } from '../../../api/models/recruiter-target-model';

/** The body of POST /recruiter-targets. */
export interface SaveTargetPayload {
  userId: string | null;
  metric: RecruiterTargetMetricConstants;
  perWeek: number;
  effectiveFrom: string;
}

/**
 * Chunk 62b: the Targets admin page's calls, hand-written like the other admin services. Every route needs ManageUsers; the server hides Spread rows from, and refuses writes by, a caller without ViewRates.
 * `GET /recruiter-targets` is wrapped in a ListItemsModel ({ items }), unwrapped here.
 */
@Injectable({ providedIn: 'root' })
export class TargetsService {
  private readonly http = inject(HttpClient);

  list(): Observable<RecruiterTargetModel[]> {
    return this.http.get<{ items: RecruiterTargetModel[] }>(`${environment.apiBaseUrl}/recruiter-targets`).pipe(map((r) => r.items));
  }

  create(payload: SaveTargetPayload): Observable<RecruiterTargetModel> {
    return this.http.post<RecruiterTargetModel>(`${environment.apiBaseUrl}/recruiter-targets`, payload);
  }

  update(id: string, payload: { perWeek: number; effectiveFrom: string }): Observable<RecruiterTargetModel> {
    return this.http.put<RecruiterTargetModel>(`${environment.apiBaseUrl}/recruiter-targets/${id}`, payload);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/recruiter-targets/${id}`);
  }
}
