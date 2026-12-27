import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { CalendarEventKindConstants } from '../../api/models/calendar-event-kind-constants';
import { CalendarModel } from '../../api/models/calendar-model';
import { UnscheduledInterviewsModel } from '../../api/models/unscheduled-interviews-model';

/** What `GET calendar` takes (Chunk 61). `from` and `to` are `YYYY-MM-DD` days, both included, at most 62 days apart. */
export interface CalendarQuery {
  from: string;
  to: string;
  /** Kinds to ask for; none means every kind the viewer may see. */
  types?: readonly CalendarEventKindConstants[];
  mine?: boolean;
}

/** The viewer's time zone as an IANA id, or '' where the browser will not say (the server then counts days in UTC). */
export function browserTimeZone(): string {
  try {
    return Intl.DateTimeFormat().resolvedOptions().timeZone ?? '';
  } catch {
    return '';
  }
}

/**
 * The Calendar's calls (Chunk 61), hand-written like the Queues page's; the shapes are the generated models. Both need the job-scoped ViewKanbanBoard gate and return only what the viewer may see (job access, confidential jobs);
 * assignment and credential events are sent only to a viewer with ViewCandidates, and the response's `kinds` says which kinds the viewer has.
 */
@Injectable({ providedIn: 'root' })
export class CalendarDataService {
  private readonly http = inject(HttpClient);

  /** GET /calendar: the events of the window in start order. */
  events(query: CalendarQuery): Observable<CalendarModel> {
    let params = new HttpParams().set('from', query.from).set('to', query.to);
    if (query.types && query.types.length > 0) params = params.set('types', query.types.join(','));
    if (query.mine) params = params.set('mine', true);
    const zone = browserTimeZone();
    if (zone) params = params.set('timeZone', zone);
    return this.http.get<CalendarModel>(`${environment.apiBaseUrl}/calendar`, { params });
  }

  /** GET /calendar/unscheduled: candidates in an interview stage with nothing booked, most urgent first (at most 200). */
  unscheduled(mine = false): Observable<UnscheduledInterviewsModel> {
    let params = new HttpParams();
    if (mine) params = params.set('mine', true);
    return this.http.get<UnscheduledInterviewsModel>(`${environment.apiBaseUrl}/calendar/unscheduled`, { params });
  }
}
