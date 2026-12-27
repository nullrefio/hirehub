import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AutomationTriggerKindConstants } from '../../api/models/automation-trigger-kind-constants';
import {
  AutomationAction,
  AutomationRule,
  AutomationRun,
  CreateActionPayload,
  CreateRulePayload,
  UpdateActionPayload,
  UpdateRulePayload,
} from '../models/automation';
import { PaginatedResult } from '../models/ticket';
import { DEFAULT_PAGE_SIZE } from '../utils/paging';

/** Real routes (AutomationController, Nullref.HireHub.RestApi.Controllers,
 * TIER0-CHUNK17-SPEC.md §8), ALL [HasPermission(ManageAutomations)] -- including ListRuns, a
 * read of a rule's own execution history, per the controller's own doc comment (an
 * AutomationRun's ActionResults/Error can reveal exactly what a rule does -- which email
 * template, which stage, which custom field -- so it stays part of the config surface's own
 * blast radius rather than a lighter read-only permission):
 * GET/POST /automations, GET/PUT/DELETE /automations/{id},
 * POST /automations/{automationRuleId}/actions, PUT/DELETE /automations/actions/{actionId},
 * GET /automations/{automationRuleId}/runs.
 *
 * Unlike shared/services/workflow.service.ts (StageTransitions aren't paged -- ListItemsModel,
 * unwrapped with .pipe(map(...))), AutomationRuleQueryModel/AutomationRunQueryModel both derive
 * from PagingCriteriaModel (CONVENTIONS.md A10), so list()/listRuns() here follow
 * shared/services/candidate.service.ts's real PaginatedResult<T> pattern instead -- confirmed
 * against the generated api/models/automation-rule-model-paginated-response-model.ts /
 * automation-run-model-paginated-response-model.ts, whose items/totalItems/pageNumber/pageSize/
 * totalPages fields are exactly PaginatedResult<T>'s own shape (the extra
 * isLastPage/noCount/noCountLookAhead/order/search/sortableFields fields on the generated type
 * are simply ignored by PaginatedResult<T>'s narrower declared shape). */
@Injectable({ providedIn: 'root' })
export class AutomationService {
  private readonly http = inject(HttpClient);

  /** GET /automations?PageNumber=&PageSize=&Search=&JobId=&TriggerKind=&IsActive= --
   * AutomationRuleQueryModel's own filters, each sent only when set, same "Record<string,
   * string> params object" convention candidate.service.ts's list() already uses. */
  list(
    search?: string,
    page = 1,
    pageSize = DEFAULT_PAGE_SIZE,
    jobId?: string,
    triggerKind?: AutomationTriggerKindConstants,
    isActive?: boolean,
  ): Observable<PaginatedResult<AutomationRule>> {
    const params: Record<string, string> = {
      pageNumber: String(page),
      pageSize: String(pageSize),
    };
    if (search) {
      params['search'] = search;
    }
    if (jobId) {
      params['jobId'] = jobId;
    }
    if (triggerKind) {
      params['triggerKind'] = triggerKind;
    }
    if (isActive !== undefined) {
      params['isActive'] = String(isActive);
    }
    return this.http.get<PaginatedResult<AutomationRule>>(
      `${environment.apiBaseUrl}/automations`,
      { params },
    );
  }

  create(payload: CreateRulePayload): Observable<AutomationRule> {
    return this.http.post<AutomationRule>(`${environment.apiBaseUrl}/automations`, payload);
  }

  get(id: string): Observable<AutomationRule> {
    return this.http.get<AutomationRule>(`${environment.apiBaseUrl}/automations/${id}`);
  }

  update(id: string, payload: UpdateRulePayload): Observable<AutomationRule> {
    return this.http.put<AutomationRule>(`${environment.apiBaseUrl}/automations/${id}`, payload);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/automations/${id}`);
  }

  addAction(ruleId: string, payload: CreateActionPayload): Observable<AutomationAction> {
    return this.http.post<AutomationAction>(
      `${environment.apiBaseUrl}/automations/${ruleId}/actions`,
      payload,
    );
  }

  updateAction(actionId: string, payload: UpdateActionPayload): Observable<AutomationAction> {
    return this.http.put<AutomationAction>(
      `${environment.apiBaseUrl}/automations/actions/${actionId}`,
      payload,
    );
  }

  deleteAction(actionId: string): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/automations/actions/${actionId}`);
  }

  /** GET /automations/{automationRuleId}/runs?PageNumber=&PageSize= -- AutomationRunQueryModel
   * carries no rule-specific filters, just the inherited paging/search/order (confirmed against
   * the real C# source -- it's a bare `PagingCriteriaModel, IValidatableObject` with no
   * additional properties at all). */
  listRuns(ruleId: string, page = 1, pageSize = DEFAULT_PAGE_SIZE): Observable<PaginatedResult<AutomationRun>> {
    const params: Record<string, string> = {
      pageNumber: String(page),
      pageSize: String(pageSize),
    };
    return this.http.get<PaginatedResult<AutomationRun>>(
      `${environment.apiBaseUrl}/automations/${ruleId}/runs`,
      { params },
    );
  }
}
