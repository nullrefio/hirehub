import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { WallboardKioskStatusModel } from '../../api/models/wallboard-kiosk-status-model';
import { WallboardKioskTokenModel } from '../../api/models/wallboard-kiosk-token-model';
import { WallboardModel } from '../../api/models/wallboard-model';

/**
 * Chunk 63e: the TV wallboard's one call, `GET wallboard`, hand-written like the desk's. Needs a signed-in staff user and no permission: counts and staff names only, plus candidate names when the company allows
 * them. `timeZone` is the screen's IANA zone and only decides where the week and "today" start.
 *
 * Kiosk link (follow-up): `getKiosk` is the same wallboard for a TV with no sign-in (`GET public/{tenant}/wallboard`), the company's kiosk token in the `X-Kiosk-Token` header, never in the URL (the auth interceptor
 * sends no staff token to the public area). `kioskStatus`, `createKioskToken` and `revokeKioskToken` manage the link (Manage Company Settings); the plaintext token is in the create answer only.
 */
@Injectable({ providedIn: 'root' })
export class WallboardService {
  private readonly http = inject(HttpClient);

  get(timeZone?: string | null): Observable<WallboardModel> {
    let params = new HttpParams();
    if (timeZone) params = params.set('timeZone', timeZone);
    return this.http.get<WallboardModel>(`${environment.apiBaseUrl}/wallboard`, { params });
  }

  getKiosk(tenantSlug: string, token: string, timeZone?: string | null): Observable<WallboardModel> {
    let params = new HttpParams();
    if (timeZone) params = params.set('timeZone', timeZone);
    return this.http.get<WallboardModel>(`${environment.apiBaseUrl}/public/${encodeURIComponent(tenantSlug)}/wallboard`, {
      params,
      headers: new HttpHeaders({ 'X-Kiosk-Token': token }),
    });
  }

  kioskStatus(): Observable<WallboardKioskStatusModel> {
    return this.http.get<WallboardKioskStatusModel>(`${environment.apiBaseUrl}/wallboard/kiosk-token`);
  }

  /** Makes the kiosk token, or replaces the current one (the old link stops working at once). */
  createKioskToken(): Observable<WallboardKioskTokenModel> {
    return this.http.post<WallboardKioskTokenModel>(`${environment.apiBaseUrl}/wallboard/kiosk-token`, {});
  }

  revokeKioskToken(): Observable<void> {
    return this.http.delete<void>(`${environment.apiBaseUrl}/wallboard/kiosk-token`);
  }
}
