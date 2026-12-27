import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { CandidateAvailabilityModel } from '../../api/models/candidate-availability-model';

/** The staff, read-only view of what a candidate said about when and where they can work (`candidates/{id}/availability`,
 * ViewCandidates). `exists` is false when they never filled it in. Only the candidate edits it, from the app. */
@Injectable({ providedIn: 'root' })
export class CandidateAvailabilityService {
  private readonly http = inject(HttpClient);

  get(candidateId: string): Observable<CandidateAvailabilityModel> {
    return this.http.get<CandidateAvailabilityModel>(`${environment.apiBaseUrl}/candidates/${candidateId}/availability`);
  }
}
