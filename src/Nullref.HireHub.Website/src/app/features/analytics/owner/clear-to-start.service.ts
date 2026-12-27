import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { apiV1AssignmentsClearToStartGet } from '../../../api/fn/assignment/api-v-1-assignments-clear-to-start-get';
import { ApiConfiguration } from '../../../api/api-configuration';
import { ClearToStartModel } from '../../../api/models/clear-to-start-model';

/**
 * Chunk 64b: the assignments starting soon that are not clear to start. Hand-written over the generated `apiV1AssignmentsClearToStartGet` function, like the other Owner-tab services,
 * so the generated `AssignmentService` (a different class from the hand-written assignment service) is not pulled in. Needs ViewCandidates; the server strips the money without ViewRates.
 */
@Injectable({ providedIn: 'root' })
export class ClearToStartService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(ApiConfiguration);

  /** `days` is the look-ahead (the server defaults it and refuses a value out of range with 422). */
  get(days?: number): Observable<ClearToStartModel> {
    return apiV1AssignmentsClearToStartGet(this.http, this.config.rootUrl, days === undefined ? {} : { days }).pipe(map((r) => r.body));
  }
}
