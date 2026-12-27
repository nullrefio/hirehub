import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { CredentialExpiryRadarModel } from '../../../api/models/credential-expiry-radar-model';
import { RenewalReminderResultModel } from '../../../api/models/renewal-reminder-result-model';

/** Hand-written, like the board's TicketService: `GET /credentials/expiring` and `POST /credentials/{id}/renewal-reminder` (Chunk 53b). The shapes are the generated models. */
@Injectable({ providedIn: 'root' })
export class CredentialRadarService {
  private readonly http = inject(HttpClient);

  /** Weekly buckets and rows for the next `days` days (the server rounds up to whole weeks, 7 to 182). `recruiterUserId` keeps one recruiter's candidates. */
  getExpiring(days: number, recruiterUserId?: string | null): Observable<CredentialExpiryRadarModel> {
    let params = new HttpParams().set('days', String(days));
    if (recruiterUserId) params = params.set('recruiterUserId', recruiterUserId);
    return this.http.get<CredentialExpiryRadarModel>(`${environment.apiBaseUrl}/credentials/expiring`, { params });
  }

  /** Needs EditCandidates. The server refuses (422) a second reminder inside 24 hours. */
  sendRenewalReminder(credentialId: string): Observable<RenewalReminderResultModel> {
    return this.http.post<RenewalReminderResultModel>(`${environment.apiBaseUrl}/credentials/${credentialId}/renewal-reminder`, {});
  }
}
