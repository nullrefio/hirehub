import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { LegalHoldScopeConstants } from '../../api/models/legal-hold-scope-constants';
import { RecordClassConstants } from '../../api/models/record-class-constants';
import {
  ComparablePosition,
  LegalHold,
  OpenHoldPayload,
  RetentionPolicy,
  SetRetentionPolicyPayload,
} from '../models/record-keeping';

/** Real routes (RecordKeepingController, Nullref.HireHub.RestApi.Controllers,
 * TIER0-CHUNK21-SPEC.md §10) -- every legal-hold/retention-policy route is
 * [HasPermission(ManageRecordRetention)]; GetComparablePositions alone is
 * [HasPermission(ViewAuditLog)] (this controller mixes two permissions per-action rather than
 * gating the whole class -- see its own doc comment for why):
 * POST /record-keeping/legal-holds, POST /record-keeping/legal-holds/{holdId}/close,
 * GET /record-keeping/legal-holds, POST /record-keeping/retention-policies,
 * GET /record-keeping/retention-policies/{recordClass},
 * GET /record-keeping/retention-policies/{recordClass}/history,
 * GET /record-keeping/comparable-positions.
 *
 * ListHolds/GetRetentionPolicyHistory/GetComparablePositions are all wrapped server-side in a
 * ListItemsModel ({ items: [...] }) -- confirmed against the generated
 * api/models/legal-hold-model-list-items-model.ts / retention-policy-model-list-items-model.ts /
 * comparable-position-model-list-items-model.ts -- unwrapped here to a plain array, the same
 * `.pipe(map((r) => r.items))` pattern shared/services/workflow.service.ts's listForPipeline()
 * already establishes: none of these three are paged (unlike automation.service.ts's
 * PaginatedResult<T> routes, whose query models derive from PagingCriteriaModel -- these three
 * don't). */
@Injectable({ providedIn: 'root' })
export class RecordKeepingService {
  private readonly http = inject(HttpClient);

  openHold(payload: OpenHoldPayload): Observable<LegalHold> {
    return this.http.post<LegalHold>(
      `${environment.apiBaseUrl}/record-keeping/legal-holds`,
      payload,
    );
  }

  closeHold(holdId: string): Observable<LegalHold> {
    return this.http.post<LegalHold>(
      `${environment.apiBaseUrl}/record-keeping/legal-holds/${holdId}/close`,
      {},
    );
  }

  /** GET /record-keeping/legal-holds?scope=&scopeId= -- both optional; omitted entirely (not
   * sent as empty strings) to list every hold across every scope, matching
   * RecordKeepingController.ListHolds's own two optional query params. */
  listHolds(scope?: LegalHoldScopeConstants, scopeId?: string): Observable<LegalHold[]> {
    const params: Record<string, string> = {};
    if (scope) {
      params['scope'] = scope;
    }
    if (scopeId) {
      params['scopeId'] = scopeId;
    }
    return this.http
      .get<{ items: LegalHold[] }>(`${environment.apiBaseUrl}/record-keeping/legal-holds`, {
        params,
      })
      .pipe(map((r) => r.items));
  }

  setRetentionPolicy(payload: SetRetentionPolicyPayload): Observable<RetentionPolicy> {
    return this.http.post<RetentionPolicy>(
      `${environment.apiBaseUrl}/record-keeping/retention-policies`,
      payload,
    );
  }

  /** GET /record-keeping/retention-policies/{recordClass}. A `null` response is a real, valid
   * state -- no policy has been set yet for this record class -- and must be handled as a clear
   * empty state, not an error. The backend seeds a default 365-day policy at tenant creation,
   * but that is not a guarantee this client-side code relies on. */
  getCurrentRetentionPolicy(
    recordClass: RecordClassConstants,
  ): Observable<RetentionPolicy | null> {
    return this.http.get<RetentionPolicy | null>(
      `${environment.apiBaseUrl}/record-keeping/retention-policies/${recordClass}`,
    );
  }

  getRetentionPolicyHistory(recordClass: RecordClassConstants): Observable<RetentionPolicy[]> {
    return this.http
      .get<{ items: RetentionPolicy[] }>(
        `${environment.apiBaseUrl}/record-keeping/retention-policies/${recordClass}/history`,
      )
      .pipe(map((r) => r.items));
  }

  /** GET /record-keeping/comparable-positions?jobId=&asOfDate= -- both required
   * (RecordKeepingController.GetComparablePositions's own [Required] query params). asOfDate is
   * sent as an ISO date-time string, the same conversion features/analytics/analytics.ts's own
   * date-range filters already use for a `type="date"` input value. */
  getComparablePositions(jobId: string, asOfDate: string): Observable<ComparablePosition[]> {
    const params: Record<string, string> = { jobId, asOfDate };
    return this.http
      .get<{ items: ComparablePosition[] }>(
        `${environment.apiBaseUrl}/record-keeping/comparable-positions`,
        { params },
      )
      .pipe(map((r) => r.items));
  }
}
