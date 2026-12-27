import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Job, CreateJobPayload, JobTemplate, UpdateJobPayload } from '../models/job';
import { JobPostingSnapshot } from '../models/job-posting-snapshot';
import { JobEventTypeConstants } from '../../api/models/job-event-type-constants';
import { LicenceReachModel } from '../../api/models/licence-reach-model';
import { NearbyCandidatesModel } from '../../api/models/nearby-candidates-model';
import { SummaryModel } from '../../api/models/summary-model';

/** Real route: GET /jobs (JobController) — unlike Candidate, not paged. Wrapped
 * server-side in a ListItemsModel ({ items: [...] }) — confirmed against swagger.json
 * (JobModelListItemsModel). Previously un-unwrapped (2026-09-24 cross-cutting fix, see
 * AGENTS.md/PROGRESS.md). */
@Injectable({ providedIn: 'root' })
export class JobService {
  private readonly http = inject(HttpClient);

  list(): Observable<Job[]> {
    return this.http
      .get<{ items: Job[] }>(`${environment.apiBaseUrl}/jobs`)
      .pipe(map((r) => r.items));
  }

  /** GET /jobs/{id} (JobController.Get, [HasJobPermission(ViewKanbanBoard, JobResourceKind.Job)])
   * -- returns a single JobModel bare, not list-wrapped (unlike list() above). */
  get(id: string): Observable<Job> {
    return this.http.get<Job>(`${environment.apiBaseUrl}/jobs/${id}`);
  }

  /** GET /jobs/{id}/licence-reach (Chunk 66b, ViewKanbanBoard on the job AND ViewCandidates): who could be sent to this job by licence, in four buckets, with names. 404 for an unknown or confidential job, 403 without the permissions. */
  licenceReach(id: string): Observable<LicenceReachModel> {
    return this.http.get<LicenceReachModel>(`${environment.apiBaseUrl}/jobs/${id}/licence-reach`);
  }

  /** GET /jobs/{id}/nearby-candidates?withinMiles= (Chunk 68c, tenant-wide ViewCandidates): the nearest 25 candidates to the job's facility within 25, 50, 100 or 250 miles. 404 for an unknown or confidential job, 403 without the permission. */
  nearbyCandidates(id: string, withinMiles: number): Observable<NearbyCandidatesModel> {
    return this.http.get<NearbyCandidatesModel>(`${environment.apiBaseUrl}/jobs/${id}/nearby-candidates`, { params: { withinMiles: String(withinMiles) } });
  }

  /** GET /jobs/{id}/summary (Chunk 57b, ViewKanbanBoard): the Summary of one job, built by the same code as a client's. A confidential job the caller cannot see is a 404. */
  summary(id: string): Observable<SummaryModel> {
    return this.http.get<SummaryModel>(`${environment.apiBaseUrl}/jobs/${id}/summary`);
  }

  /** POST /jobs (JobController.Create, [HasPermission(ManageJobs)]) -- creates a new job and
   * returns the resulting JobModel. pipelineId/isConfidential are only settable here; both are
   * immutable after creation server-side (see UpdateJobPayload). */
  create(payload: CreateJobPayload): Observable<Job> {
    return this.http.post<Job>(`${environment.apiBaseUrl}/jobs`, payload);
  }

  /** PUT /jobs/{id} (JobController.Update, [HasJobPermission(ManageJobs, JobResourceKind.Job)])
   * -- updates an existing job's title/description/location/compensation and returns the
   * resulting JobModel. No pipelineId/isConfidential in the payload -- UpdateJobModel has no
   * such fields server-side. */
  update(id: string, payload: UpdateJobPayload): Observable<Job> {
    return this.http.put<Job>(`${environment.apiBaseUrl}/jobs/${id}`, payload);
  }

  /** GET /jobs/{id}/posting-history (JobController.GetPostingHistory, [ManageJobs]) -- every
   * JobPostingSnapshot row captured for this job's Posted events, newest first (the server
   * already orders by CapturedAt descending -- see JobService.GetPostingHistory). Wrapped
   * server-side in a ListItemsModel, the same `.pipe(map((r) => r.items))` pattern this file's
   * own list() above already uses. */
  getPostingHistory(jobId: string): Observable<JobPostingSnapshot[]> {
    return this.http
      .get<{ items: JobPostingSnapshot[] }>(
        `${environment.apiBaseUrl}/jobs/${jobId}/posting-history`,
      )
      .pipe(map((r) => r.items));
  }

  /** GET /jobs/templates (JobController.ListTemplates, [ManageJobs]) -- the setup wizard's sample jobs. Static server-side
   * data, so it is fetched on demand and not cached. */
  templates(): Observable<JobTemplate[]> {
    return this.http
      .get<{ items: JobTemplate[] }>(`${environment.apiBaseUrl}/jobs/templates`)
      .pipe(map((r) => r.items));
  }

  /** POST /jobs/{id}/events (JobController.RecordEvent, [ManageJobs]) -- records a lifecycle event (Opened, Posted, ...) and
   * returns the resulting job. A job is on the career site once it has been Opened and Posted. */
  recordEvent(id: string, eventType: JobEventTypeConstants, note?: string | null): Observable<Job> {
    return this.http.post<Job>(`${environment.apiBaseUrl}/jobs/${id}/events`, { eventType, note: note ?? null });
  }
}
