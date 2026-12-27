import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  SaveScorecardAttributePayload,
  SaveScorecardCategoryPayload,
  SaveScorecardPayload,
  Scorecard,
  ScorecardAttribute,
  ScorecardCategory,
} from '../models/scorecard';

/**
 * Real routes (JobController, Nullref.HireHub.RestApi.Controllers), all
 * [HasPermission(ManageJobs)]:
 *   GET    /jobs/{jobId}/scorecard                                         -> ScorecardModel (404 if the job has no scorecard yet — there is no separate "has scorecard" flag on Job)
 *   POST   /jobs/{jobId}/scorecard                                         -> ScorecardModel (rejects a second create for a job that already has one)
 *   PUT    /jobs/{jobId}/scorecard                                         -> ScorecardModel
 *   POST   /jobs/{jobId}/scorecard/categories                              -> ScorecardCategoryModel (server-enforced max 4 categories/scorecard)
 *   PUT    /jobs/{jobId}/scorecard/categories/{categoryId}                 -> ScorecardCategoryModel
 *   DELETE /jobs/{jobId}/scorecard/categories/{categoryId}                 -> void (rejected if an attribute in this category already has a real interviewer rating against it)
 *   POST   /jobs/{jobId}/scorecard/categories/{categoryId}/attributes      -> ScorecardAttributeModel (server-enforced max 6 attributes/category)
 *   PUT    /jobs/{jobId}/scorecard/attributes/{attributeId}                -> ScorecardAttributeModel
 *   DELETE /jobs/{jobId}/scorecard/attributes/{attributeId}                -> void (same real-rating-reference rejection as category delete)
 *
 * This service is the whole scorecard CRUD surface for a job and is meant to be reused
 * unmodified by other features that need to read or edit a job's scorecard catalog (the
 * catalog editor in features/jobs/job-scorecard, and — per Website/AGENTS.md's Chunk 11
 * (scorecards half) design notes — a later interview-kit builder and scorecard submission
 * form). Keep its shape as "the whole CRUD surface," not narrowed to one screen's needs.
 */
@Injectable({ providedIn: 'root' })
export class ScorecardService {
  private readonly http = inject(HttpClient);

  get(jobId: string): Observable<Scorecard> {
    return this.http.get<Scorecard>(`${environment.apiBaseUrl}/jobs/${jobId}/scorecard`);
  }

  create(jobId: string, payload: SaveScorecardPayload): Observable<Scorecard> {
    return this.http.post<Scorecard>(`${environment.apiBaseUrl}/jobs/${jobId}/scorecard`, payload);
  }

  update(jobId: string, payload: SaveScorecardPayload): Observable<Scorecard> {
    return this.http.put<Scorecard>(`${environment.apiBaseUrl}/jobs/${jobId}/scorecard`, payload);
  }

  addCategory(jobId: string, payload: SaveScorecardCategoryPayload): Observable<ScorecardCategory> {
    return this.http.post<ScorecardCategory>(
      `${environment.apiBaseUrl}/jobs/${jobId}/scorecard/categories`,
      payload,
    );
  }

  updateCategory(
    jobId: string,
    categoryId: string,
    payload: SaveScorecardCategoryPayload,
  ): Observable<ScorecardCategory> {
    return this.http.put<ScorecardCategory>(
      `${environment.apiBaseUrl}/jobs/${jobId}/scorecard/categories/${categoryId}`,
      payload,
    );
  }

  deleteCategory(jobId: string, categoryId: string): Observable<void> {
    return this.http.delete<void>(
      `${environment.apiBaseUrl}/jobs/${jobId}/scorecard/categories/${categoryId}`,
    );
  }

  addAttribute(
    jobId: string,
    categoryId: string,
    payload: SaveScorecardAttributePayload,
  ): Observable<ScorecardAttribute> {
    return this.http.post<ScorecardAttribute>(
      `${environment.apiBaseUrl}/jobs/${jobId}/scorecard/categories/${categoryId}/attributes`,
      payload,
    );
  }

  updateAttribute(
    jobId: string,
    attributeId: string,
    payload: SaveScorecardAttributePayload,
  ): Observable<ScorecardAttribute> {
    return this.http.put<ScorecardAttribute>(
      `${environment.apiBaseUrl}/jobs/${jobId}/scorecard/attributes/${attributeId}`,
      payload,
    );
  }

  deleteAttribute(jobId: string, attributeId: string): Observable<void> {
    return this.http.delete<void>(
      `${environment.apiBaseUrl}/jobs/${jobId}/scorecard/attributes/${attributeId}`,
    );
  }
}
