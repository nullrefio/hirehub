import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  InterviewKit,
  SaveInterviewKitPayload,
  ScorecardAttributeCoverage,
} from '../models/interview-kit';

/**
 * Real routes:
 *   GET  /interview-panels/{panelId}/kit                                 -> InterviewKitModel
 *     (InterviewKitController.Get resolves panelId -> ticketId internally and checks job-scoped
 *     ViewCandidates; a 404/403 both mean "no kit yet or can't see it" here — treat a failed GET
 *     the same way job-scorecard.ts treats a 404 for "no scorecard yet", per the plan.)
 *   POST /interview-panels/{panelId}/kit                                 -> InterviewKitModel
 *     [HasPermission(ManageJobs)] — see this file's own flagged gap below.
 *   PUT  /interview-panels/{panelId}/kit                                 -> InterviewKitModel
 *     [HasPermission(ManageJobs)] — same gap.
 *   GET  /tickets/{ticketId}/scorecard-attribute-coverage?excludeInterviewKitId={id}
 *     -> ListItemsModel<ScorecardAttributeCoverageModel>, job-scoped ViewCandidates.
 *
 * **Second instance of the ManageJobs/EditCandidates permission-scoping gap flagged in
 * job-role-actor.service.ts:** Create/Update here are [HasPermission(ManageJobs)], not
 * EditCandidates and not job-scoped, so a caller who can schedule the panel itself
 * (EditCandidates, via TicketController) may not be able to build its kit. Calling the real
 * endpoints as they exist — restating the gap, not working around it, same posture the
 * controller's own doc comment and Services.Core/AGENTS.md's Chunk 2 section already take for
 * the analogous TicketController gaps.
 */
@Injectable({ providedIn: 'root' })
export class InterviewKitService {
  private readonly http = inject(HttpClient);

  get(panelId: string): Observable<InterviewKit> {
    return this.http.get<InterviewKit>(
      `${environment.apiBaseUrl}/interview-panels/${panelId}/kit`,
    );
  }

  create(panelId: string, payload: SaveInterviewKitPayload): Observable<InterviewKit> {
    return this.http.post<InterviewKit>(
      `${environment.apiBaseUrl}/interview-panels/${panelId}/kit`,
      payload,
    );
  }

  update(panelId: string, payload: SaveInterviewKitPayload): Observable<InterviewKit> {
    return this.http.put<InterviewKit>(
      `${environment.apiBaseUrl}/interview-panels/${panelId}/kit`,
      payload,
    );
  }

  /** excludeInterviewKitId should be passed when editing an existing kit (so it doesn't count
   * itself) and omitted when creating a new one. */
  getCoverage(
    ticketId: string,
    excludeInterviewKitId?: string,
  ): Observable<ScorecardAttributeCoverage[]> {
    const params: Record<string, string> = {};
    if (excludeInterviewKitId) params['excludeInterviewKitId'] = excludeInterviewKitId;
    return this.http
      .get<{ items: ScorecardAttributeCoverage[] }>(
        `${environment.apiBaseUrl}/tickets/${ticketId}/scorecard-attribute-coverage`,
        { params },
      )
      .pipe(map((r) => r.items));
  }
}
