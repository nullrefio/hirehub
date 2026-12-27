import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { JobRoleActor } from '../models/job-role-actor';

/**
 * Real route: GET /jobs/{jobId}/actors (JobController.ListActors) -> ListItemsModel<JobRoleActorModel>,
 * unwrapped here to a plain array, matching TicketService.getEmails()'s own unwrap pattern.
 *
 * **Permission-scoping gap, same category as OutcomeReasonController.List (already flagged
 * once this chunk):** this endpoint is [HasPermission(ManageJobs)], not job-scoped and not
 * EditCandidates. A caller who holds only EditCandidates (enough to schedule an InterviewPanel
 * via TicketController.CreateInterviewPanel) but not the tenant-wide ManageJobs permission will
 * get a 403 fetching the eligible-participant list needed to build that panel's participant
 * picker. Calling the real endpoint as it exists, not working around it — see
 * features/board/ticket-detail/ticket-detail.ts's handling of a failed fetch here (degrades to
 * an empty picker rather than blocking the rest of the panel, same best-effort posture
 * TicketLookupService already uses for its own permission-gated /users fetch).
 */
@Injectable({ providedIn: 'root' })
export class JobRoleActorService {
  private readonly http = inject(HttpClient);

  list(jobId: string): Observable<JobRoleActor[]> {
    return this.http
      .get<{ items: JobRoleActor[] }>(`${environment.apiBaseUrl}/jobs/${jobId}/actors`)
      .pipe(map((r) => r.items));
  }
}
