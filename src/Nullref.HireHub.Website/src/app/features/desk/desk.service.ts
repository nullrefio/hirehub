import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { DeskModel } from '../../api/models/desk-model';

/**
 * My Desk (Chunk 55a), hand-written like the board's TicketService. One call, `GET desk/me`, needs a signed-in user and no permission: every number and line is the caller's own, and the server
 * leaves out what the caller may not see (the credentials tile and the ending-soon lines come back absent without ViewCandidates). `timeZone` is the browser's IANA zone and only decides where
 * the Monday-to-Sunday weeks start.
 */
@Injectable({ providedIn: 'root' })
export class DeskService {
  private readonly http = inject(HttpClient);

  get(timeZone?: string | null): Observable<DeskModel> {
    let params = new HttpParams();
    if (timeZone) params = params.set('timeZone', timeZone);
    return this.http.get<DeskModel>(`${environment.apiBaseUrl}/desk/me`, { params });
  }
}
