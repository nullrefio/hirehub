import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, shareReplay, tap, throwError } from 'rxjs';
import { WorkflowModel } from '../../api/models/workflow-model';
import { environment } from '../../../environments/environment';
import { SessionCache } from '../../core/auth/session-cache';
import { CreatePipelineFromTemplatePayload, Pipeline, PipelineStage, PipelineTemplate } from '../models/pipeline';

/** PipelineController: GET /pipelines, GET /pipelines/default, GET /pipelines/{id}.
 * Writes are gated on ManagePipelines; the only one with UI is the stage limits editor
 * (updateStage, Chunk 52c) on Admin > Pipeline Workflow.
 *
 * defaultStages() (the tenant's default pipeline's stages only) was removed here once the
 * board grew pipeline tabs and the ticket-detail drawer started resolving its own ticket's
 * job's pipeline (Chunk 41) — both callers now use list() directly and pick the pipeline they
 * need themselves. */
@Injectable({ providedIn: 'root' })
export class PipelineService {
  private readonly http = inject(HttpClient);

  /** Cached: the board asks for this on every load and pipelines change rarely. Wrapped
   * server-side in a ListItemsModel ({ items: [...] }) — confirmed against swagger.json
   * (PipelineModelListItemsModel). Previously un-unwrapped: a caller received a
   * { items, search, order } object instead of an array, so its own .find() found nothing
   * and the board silently rendered zero columns (2026-09-24 cross-cutting fix, see
   * AGENTS.md/PROGRESS.md). */
  private pipelines$?: Observable<Pipeline[]>;
  /** Per-pipeline workflow graph cache (board's "Explain workflow" dialog + move gating). A failed
   * request evicts itself so "Try again" really retries. */
  private readonly workflows = new Map<string, Observable<WorkflowModel>>();

  constructor() {
    // Pipelines are per-tenant: drop the cache on logout/login (SessionCache).
    inject(SessionCache).register(() => {
      this.pipelines$ = undefined;
      this.workflows.clear();
    });
  }

  list(): Observable<Pipeline[]> {
    this.pipelines$ ??= this.http
      .get<{ items: Pipeline[] }>(`${environment.apiBaseUrl}/pipelines`)
      .pipe(
        map((r) => r.items),
        shareReplay({ bufferSize: 1, refCount: false }),
      );
    return this.pipelines$;
  }

  /** GET /pipelines/{id}/workflow -- the pipeline's stages plus its allowed transitions
   * (fromStageId === null means "from any Active-kind stage"). Read-only; cached per pipeline. */
  workflow(pipelineId: string): Observable<WorkflowModel> {
    let cached = this.workflows.get(pipelineId);
    if (!cached) {
      cached = this.http.get<WorkflowModel>(`${environment.apiBaseUrl}/pipelines/${pipelineId}/workflow`).pipe(
        catchError((err) => {
          this.workflows.delete(pipelineId);
          return throwError(() => err);
        }),
        shareReplay({ bufferSize: 1, refCount: false }),
      );
      this.workflows.set(pipelineId, cached);
    }
    return cached;
  }

  /** GET /pipelines/templates ([ManagePipelines]) -- the setup wizard's starter pipelines. Static server-side data. */
  templates(): Observable<PipelineTemplate[]> {
    return this.http
      .get<{ items: PipelineTemplate[] }>(`${environment.apiBaseUrl}/pipelines/templates`)
      .pipe(map((r) => r.items));
  }

  /** POST /pipelines/from-template ([ManagePipelines]) -- creates a pipeline with a template's stages, optionally as the
   * tenant's default. Drops the cached list so the board sees the new pipeline. */
  createFromTemplate(payload: CreatePipelineFromTemplatePayload): Observable<Pipeline> {
    return this.http
      .post<Pipeline>(`${environment.apiBaseUrl}/pipelines/from-template`, payload)
      .pipe(tap(() => (this.pipelines$ = undefined)));
  }

  /** PUT /pipelines/stages/{id} ([ManagePipelines]) -- sets a stage's soft ticket limits (Chunk 52c). The endpoint replaces
   * every field, so the rest of the loaded stage is echoed back unchanged. Drops the cached list so the board picks the
   * new limits up on its next load. */
  updateStage(stage: PipelineStage, limits: { minTickets: number | null; maxTickets: number | null }): Observable<PipelineStage> {
    const body = {
      name: stage.name,
      candidateFacingName: stage.candidateFacingName ?? null,
      kind: stage.kind,
      milestone: stage.milestone,
      isSelectionProcedure: stage.isSelectionProcedure,
      targetDays: stage.targetDays ?? null,
      minTickets: limits.minTickets,
      maxTickets: limits.maxTickets,
    };
    return this.http
      .put<PipelineStage>(`${environment.apiBaseUrl}/pipelines/stages/${stage.id}`, body)
      .pipe(tap(() => (this.pipelines$ = undefined)));
  }
}
