import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { DigestChannelConstants } from '../../../api/models/digest-channel-constants';
import { DigestOptionsModel } from '../../../api/models/digest-options-model';
import { DigestSectionConstants } from '../../../api/models/digest-section-constants';
import { DigestSendResultModel } from '../../../api/models/digest-send-result-model';
import { ScheduledDigestModel } from '../../../api/models/scheduled-digest-model';

/** The body of POST /digests and PUT /digests/{id}. */
export interface SaveDigestPayload {
  dayOfWeek: number;
  hour: number;
  timeZone: string;
  channel: DigestChannelConstants;
  chatChannelId: string | null;
  sections: DigestSectionConstants[];
  isActive: boolean;
}

/**
 * Chunk 63d: the weekly digest settings' calls, hand-written like the other feature services. Every route is the signed-in user's own (no permission): a digest is built with the caller's permissions and nobody
 * else's is ever listed. `GET /digests` is wrapped in a ListItemsModel ({ items }), unwrapped here.
 */
@Injectable({ providedIn: 'root' })
export class DigestService {
  private readonly http = inject(HttpClient);

  list(): Observable<ScheduledDigestModel[]> {
    return this.http.get<{ items: ScheduledDigestModel[] }>(`${environment.apiBaseUrl}/digests`).pipe(map((r) => r.items));
  }

  options(): Observable<DigestOptionsModel> {
    return this.http.get<DigestOptionsModel>(`${environment.apiBaseUrl}/digests/options`);
  }

  create(payload: SaveDigestPayload): Observable<ScheduledDigestModel> {
    return this.http.post<ScheduledDigestModel>(`${environment.apiBaseUrl}/digests`, payload);
  }

  update(id: string, payload: SaveDigestPayload): Observable<ScheduledDigestModel> {
    return this.http.put<ScheduledDigestModel>(`${environment.apiBaseUrl}/digests/${id}`, payload);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/digests/${id}`);
  }

  sendNow(id: string): Observable<DigestSendResultModel> {
    return this.http.post<DigestSendResultModel>(`${environment.apiBaseUrl}/digests/${id}/send-now`, {});
  }
}
