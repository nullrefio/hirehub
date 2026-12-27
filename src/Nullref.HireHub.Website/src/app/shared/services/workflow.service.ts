import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  CreateStageTransitionPayload,
  CreateTransitionEffectPayload,
  CreateTransitionRulePayload,
  StageTransition,
  TransitionEffect,
  TransitionRule,
  UpdateStageTransitionPayload,
  UpdateTransitionEffectPayload,
  UpdateTransitionRulePayload,
} from '../models/workflow';

/** Real routes (PipelineController, Nullref.HireHub.RestApi.Controllers, TIER0-CHUNK16-SPEC.md
 * §8), all [HasPermission(ManagePipelines)]:
 * GET/POST /pipelines/{pipelineId}/transitions, PUT/DELETE /pipelines/transitions/{transitionId},
 * POST /pipelines/transitions/{transitionId}/rules, PUT/DELETE /pipelines/rules/{ruleId},
 * POST /pipelines/transitions/{transitionId}/effects, PUT/DELETE /pipelines/effects/{effectId}. */
@Injectable({ providedIn: 'root' })
export class WorkflowService {
  private readonly http = inject(HttpClient);

  /** GET /pipelines/{pipelineId}/transitions. Wrapped server-side in a ListItemsModel
   * ({ items: [...] }) — confirmed against PipelineController.ListTransitions's own
   * ActionResult<ListItemsModel<StageTransitionModel>> signature — unwrapped here to a plain
   * array, the same `.pipe(map((r) => r.items))` pattern this app's other list-endpoint services
   * use (see the 2026-09-24 cross-cutting fix, AGENTS.md/PROGRESS.md, for why this matters). */
  listForPipeline(pipelineId: string): Observable<StageTransition[]> {
    return this.http
      .get<{ items: StageTransition[] }>(
        `${environment.apiBaseUrl}/pipelines/${pipelineId}/transitions`,
      )
      .pipe(map((r) => r.items));
  }

  /** Body = CreateStageTransitionModel. Deliberately does not send pipelineId as part of the
   * payload type (see CreateStageTransitionPayload's own doc comment) — the route segment below
   * is what the server actually uses. */
  createTransition(
    pipelineId: string,
    payload: CreateStageTransitionPayload,
  ): Observable<StageTransition> {
    return this.http.post<StageTransition>(
      `${environment.apiBaseUrl}/pipelines/${pipelineId}/transitions`,
      payload,
    );
  }

  updateTransition(
    transitionId: string,
    payload: UpdateStageTransitionPayload,
  ): Observable<StageTransition> {
    return this.http.put<StageTransition>(
      `${environment.apiBaseUrl}/pipelines/transitions/${transitionId}`,
      payload,
    );
  }

  deleteTransition(transitionId: string): Observable<void> {
    return this.http.delete<void>(
      `${environment.apiBaseUrl}/pipelines/transitions/${transitionId}`,
    );
  }

  addRule(
    transitionId: string,
    payload: CreateTransitionRulePayload,
  ): Observable<TransitionRule> {
    return this.http.post<TransitionRule>(
      `${environment.apiBaseUrl}/pipelines/transitions/${transitionId}/rules`,
      payload,
    );
  }

  updateRule(ruleId: string, payload: UpdateTransitionRulePayload): Observable<TransitionRule> {
    return this.http.put<TransitionRule>(
      `${environment.apiBaseUrl}/pipelines/rules/${ruleId}`,
      payload,
    );
  }

  deleteRule(ruleId: string): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/pipelines/rules/${ruleId}`);
  }

  addEffect(
    transitionId: string,
    payload: CreateTransitionEffectPayload,
  ): Observable<TransitionEffect> {
    return this.http.post<TransitionEffect>(
      `${environment.apiBaseUrl}/pipelines/transitions/${transitionId}/effects`,
      payload,
    );
  }

  updateEffect(
    effectId: string,
    payload: UpdateTransitionEffectPayload,
  ): Observable<TransitionEffect> {
    return this.http.put<TransitionEffect>(
      `${environment.apiBaseUrl}/pipelines/effects/${effectId}`,
      payload,
    );
  }

  deleteEffect(effectId: string): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/pipelines/effects/${effectId}`);
  }
}
