import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  Candidate,
  CandidateNote,
  CandidateResumeUploadResult,
  CandidateTimelineEvent,
  SetHomeLocationPayload,
  UpdateCandidatePayload,
} from '../../shared/models/candidate';

/** Real routes (CandidateController), all [Authorize] + per-action [HasPermission]: GET
 * /candidates/{id} (ViewCandidates), PUT /candidates/{id} (EditCandidates, full replace — see
 * UpdateCandidatePayload's own doc comment), GET /candidates/{id}/resume (ViewCandidates, raw
 * file bytes), POST /candidates/{id}/resume (EditCandidates, multipart/form-data, field name
 * "file"), GET /candidates/{id}/timeline (ViewCandidates), GET /candidates/{id}/notes
 * (ViewCandidates), POST /candidates/{id}/notes (EditCandidates), POST /candidates/{id}/tags
 * (EditCandidates), DELETE /candidates/{id}/tags/{tag} (EditCandidates). */
@Injectable({ providedIn: 'root' })
export class CandidateService {
  private readonly http = inject(HttpClient);

  get(id: string): Observable<Candidate> {
    return this.http.get<Candidate>(`${environment.apiBaseUrl}/candidates/${id}`);
  }

  /** PUT /candidates/{id} — full replace. Callers must send every field UpdateCandidatePayload
   * declares, or the server wipes whatever is omitted. */
  update(id: string, payload: UpdateCandidatePayload): Observable<Candidate> {
    return this.http.put<Candidate>(`${environment.apiBaseUrl}/candidates/${id}`, payload);
  }

  /** PUT /candidates/{id}/home-location (EditCandidates) — replaces city, state and ZIP together (blank clears); 422 with a message for a malformed ZIP, an unknown state or a city over 100 characters. */
  setHomeLocation(id: string, payload: SetHomeLocationPayload): Observable<Candidate> {
    return this.http.put<Candidate>(`${environment.apiBaseUrl}/candidates/${id}/home-location`, payload);
  }

  /** GET /candidates/{id}/notes — oldest-first from the API. Wrapped server-side in a
   * ListItemsModel ({ items: [...] }), flattened here so callers get a plain array. */
  getNotes(id: string): Observable<CandidateNote[]> {
    return this.http
      .get<{ items: CandidateNote[] }>(`${environment.apiBaseUrl}/candidates/${id}/notes`)
      .pipe(map((r) => r.items));
  }

  addNote(id: string, body: string): Observable<CandidateNote> {
    return this.http.post<CandidateNote>(`${environment.apiBaseUrl}/candidates/${id}/notes`, {
      body,
    });
  }

  /** GET /candidates/{id}/timeline — already chronologically ordered by the server. Wrapped
   * server-side in a ListItemsModel, flattened here the same way getNotes() is. */
  getTimeline(id: string): Observable<CandidateTimelineEvent[]> {
    return this.http
      .get<{ items: CandidateTimelineEvent[] }>(
        `${environment.apiBaseUrl}/candidates/${id}/timeline`,
      )
      .pipe(map((r) => r.items));
  }

  addTag(id: string, tag: string): Observable<Candidate> {
    return this.http.post<Candidate>(`${environment.apiBaseUrl}/candidates/${id}/tags`, { tag });
  }

  /** DELETE /candidates/{id}/tags/{tag} — tag is a route segment, so it must be
   * URL-encoded (tags are free text and may contain characters like "/" or "&"). */
  removeTag(id: string, tag: string): Observable<Candidate> {
    return this.http.delete<Candidate>(
      `${environment.apiBaseUrl}/candidates/${id}/tags/${encodeURIComponent(tag)}`,
    );
  }

  /** POST /candidates/{id}/resume — multipart/form-data, field name "file". Never fails just
   * because parsing did; CandidateResumeUploadResult.parsedFields may simply be null. */
  uploadResume(id: string, file: File): Observable<CandidateResumeUploadResult> {
    const formData = new FormData();
    formData.append('file', file);
    return this.http.post<CandidateResumeUploadResult>(
      `${environment.apiBaseUrl}/candidates/${id}/resume`,
      formData,
    );
  }

  /** GET /candidates/{id}/resume — raw file bytes, no reliable Content-Disposition. The auth
   * interceptor attaches the bearer token to HttpClient requests but not to a plain <a href>, so
   * this must be fetched as a blob and saved via a temporary object-URL anchor (see
   * CandidateProfileComponent.downloadResume). */
  downloadResume(id: string): Observable<Blob> {
    return this.http.get(`${environment.apiBaseUrl}/candidates/${id}/resume`, {
      responseType: 'blob',
    });
  }
}
