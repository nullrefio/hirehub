import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ScorecardSubmission, SaveScorecardSubmissionPayload } from '../models/scorecard-submission';

/**
 * Real routes (ScorecardSubmissionController, route `interview-kits/{kitId}/submissions` —
 * keyed by the InterviewKit's own `id`, NOT by InterviewPanel id; callers resolve `kit.id` via
 * InterviewKitService.get(panelId) first):
 *   GET  /interview-kits/{kitId}/submissions        [HasPermission(SubmitScorecard, ViewScorecards)]
 *     -> ListItemsModel<ScorecardSubmissionModel>. The server decides visibility, not the
 *     client: this may come back as just the caller's own row, or every panelist's row,
 *     depending on server-side state (own submission already Submitted, or the caller holds the
 *     tenant-wide ViewScorecards bypass). Render exactly what comes back — do not infer or
 *     pre-compute which case applies (see features/interview-kits/submission-review).
 *   GET  /interview-kits/{kitId}/submissions/mine    [HasPermission(SubmitScorecard)]
 *     -> ScorecardSubmissionModel. 404 means no draft/submission exists yet — start from an
 *     empty draft, same "404 means doesn't exist yet" treatment job-scorecard.ts already uses.
 *   PUT  /interview-kits/{kitId}/submissions/mine    [HasPermission(SubmitScorecard)]
 *     -> ScorecardSubmissionModel. Idempotent upsert while Status == Draft; rejects once
 *     already Submitted. Also rejects (a real server-side check, not just a permission gate) if
 *     the caller isn't an InterviewPanelParticipant on the kit's panel — no client-side
 *     pre-check is possible; surface the rejection via extractServerErrorMessage.
 *   POST /interview-kits/{kitId}/submissions/mine/submit    [HasPermission(SubmitScorecard)]
 *     -> ScorecardSubmissionModel. Sets Status = Submitted; rejects if overallRecommendation is
 *     still null (mirrored client-side as a disabled Submit button, not just a caught 400).
 */
@Injectable({ providedIn: 'root' })
export class ScorecardSubmissionService {
  private readonly http = inject(HttpClient);

  list(kitId: string): Observable<ScorecardSubmission[]> {
    return this.http
      .get<{ items: ScorecardSubmission[] }>(
        `${environment.apiBaseUrl}/interview-kits/${kitId}/submissions`,
      )
      .pipe(map((r) => r.items));
  }

  getMine(kitId: string): Observable<ScorecardSubmission> {
    return this.http.get<ScorecardSubmission>(
      `${environment.apiBaseUrl}/interview-kits/${kitId}/submissions/mine`,
    );
  }

  saveMine(
    kitId: string,
    payload: SaveScorecardSubmissionPayload,
  ): Observable<ScorecardSubmission> {
    return this.http.put<ScorecardSubmission>(
      `${environment.apiBaseUrl}/interview-kits/${kitId}/submissions/mine`,
      payload,
    );
  }

  submitMine(kitId: string): Observable<ScorecardSubmission> {
    return this.http.post<ScorecardSubmission>(
      `${environment.apiBaseUrl}/interview-kits/${kitId}/submissions/mine/submit`,
      {},
    );
  }
}
