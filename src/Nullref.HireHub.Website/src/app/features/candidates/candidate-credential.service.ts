import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { CandidateCredentialModel } from '../../api/models/candidate-credential-model';
import { CandidateLicenceStatesModel } from '../../api/models/candidate-licence-states-model';

/** The staff side of the candidate's credential wallet (CandidateCredentialController, `candidates/{candidateId}/credentials`):
 * list/view/file need ViewCandidates, verify/reject need EditCandidates. Hand-written like the rest of this feature's calls (the
 * generated client has the same routes in `api/services/candidate-credential.service.ts`). The file is only ever served to an
 * authenticated request, so it is fetched as a blob and opened from an object URL, never linked. */
@Injectable({ providedIn: 'root' })
export class CandidateCredentialService {
  private readonly http = inject(HttpClient);

  private url(candidateId: string, rest = ''): string {
    return `${environment.apiBaseUrl}/candidates/${candidateId}/credentials${rest}`;
  }

  /** The wallet, newest first. Wrapped server-side in a ListItemsModel and flattened here. */
  list(candidateId: string): Observable<CandidateCredentialModel[]> {
    return this.http.get<{ items: CandidateCredentialModel[] }>(this.url(candidateId)).pipe(map((r) => r.items));
  }

  /** Chunk 53c: the states the candidate is licensed in (verified licences only, compact licences expanded to member states, expired ones flagged). Needs ViewCandidates. */
  licenceStates(candidateId: string): Observable<CandidateLicenceStatesModel> {
    return this.http.get<CandidateLicenceStatesModel>(`${environment.apiBaseUrl}/candidates/${candidateId}/licence-states`);
  }

  /** One credential; the server writes a View audit entry for this call. */
  get(candidateId: string, credentialId: string): Observable<CandidateCredentialModel> {
    return this.http.get<CandidateCredentialModel>(this.url(candidateId, `/${credentialId}`));
  }

  /** The stored file's bytes (audited as a View). */
  file(candidateId: string, credentialId: string): Observable<Blob> {
    return this.http.get(this.url(candidateId, `/${credentialId}/file`), { responseType: 'blob' });
  }

  verify(candidateId: string, credentialId: string): Observable<CandidateCredentialModel> {
    return this.http.post<CandidateCredentialModel>(this.url(candidateId, `/${credentialId}/verify`), {});
  }

  /** The reason is shown to the candidate in the app and in the notification, so it must be something they can act on. */
  reject(candidateId: string, credentialId: string, reason: string): Observable<CandidateCredentialModel> {
    return this.http.post<CandidateCredentialModel>(this.url(candidateId, `/${credentialId}/reject`), { reason });
  }
}
