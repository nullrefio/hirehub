import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { JobKickoff, SaveJobKickoffPayload } from '../models/job-kickoff';

/**
 * Real routes (JobController, Nullref.HireHub.RestApi.Controllers), base `jobs/{id}/kickoff`:
 *   GET  /jobs/{id}/kickoff                        [HasJobPermission(ViewCandidates, Job)] (job-scoped) -> JobKickoffModel (404 if the job has no kickoff yet — no separate "has kickoff" flag on Job, same 404-means-absent shape GET /jobs/{id}/scorecard already uses)
 *   POST /jobs/{id}/kickoff                        [HasPermission(ManageJobs)] (tenant-wide) -> JobKickoffModel (rejects a second create for a job that already has one)
 *   PUT  /jobs/{id}/kickoff                        [HasPermission(ManageJobs)] -> JobKickoffModel (editing does NOT clear any existing signature — a deliberate, documented backend Known Gap, not a bug to work around client-side)
 *   POST /jobs/{id}/kickoff/sign-hiring-manager     [HasJobPermission(ViewCandidates, Job)] (coarse gate only) -> JobKickoffModel
 *   POST /jobs/{id}/kickoff/sign-recruiter          same shape
 *   POST /jobs/{id}/kickoff/sign-coordinator        same shape
 *
 * Every sign action's REAL authorization is inside the service, not the permission attribute: it
 * checks whether the caller holds a JobRoleActor row for (JobId, THAT specific JobRole, caller's
 * own UserId), and rejects if not, or if that slot is already signed by anyone. The
 * [HasJobPermission(ViewCandidates, Job)] attribute above is only the coarse "can you reach this
 * action at all" gate — job-scorecard.ts's own client-side enable/disable check against
 * JobRoleActorService is a UX hint only, never the real backstop.
 */
@Injectable({ providedIn: 'root' })
export class JobKickoffService {
  private readonly http = inject(HttpClient);

  get(jobId: string): Observable<JobKickoff> {
    return this.http.get<JobKickoff>(`${environment.apiBaseUrl}/jobs/${jobId}/kickoff`);
  }

  create(jobId: string, payload: SaveJobKickoffPayload): Observable<JobKickoff> {
    return this.http.post<JobKickoff>(`${environment.apiBaseUrl}/jobs/${jobId}/kickoff`, payload);
  }

  update(jobId: string, payload: SaveJobKickoffPayload): Observable<JobKickoff> {
    return this.http.put<JobKickoff>(`${environment.apiBaseUrl}/jobs/${jobId}/kickoff`, payload);
  }

  signAsHiringManager(jobId: string): Observable<JobKickoff> {
    return this.http.post<JobKickoff>(
      `${environment.apiBaseUrl}/jobs/${jobId}/kickoff/sign-hiring-manager`,
      {},
    );
  }

  signAsRecruiter(jobId: string): Observable<JobKickoff> {
    return this.http.post<JobKickoff>(
      `${environment.apiBaseUrl}/jobs/${jobId}/kickoff/sign-recruiter`,
      {},
    );
  }

  signAsCoordinator(jobId: string): Observable<JobKickoff> {
    return this.http.post<JobKickoff>(
      `${environment.apiBaseUrl}/jobs/${jobId}/kickoff/sign-coordinator`,
      {},
    );
  }
}
