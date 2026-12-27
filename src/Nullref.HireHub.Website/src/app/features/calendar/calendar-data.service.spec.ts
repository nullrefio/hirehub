import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { CalendarEventKindConstants } from '../../api/models/calendar-event-kind-constants';
import { CalendarDataService } from './calendar-data.service';

describe('CalendarDataService', () => {
  const base = `${environment.apiBaseUrl}/calendar`;
  let service: CalendarDataService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(CalendarDataService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('asks for the window with the viewer\'s time zone, and only sends mine and the kinds when they are set', () => {
    service.events({ from: '2026-09-28', to: '2026-11-01' }).subscribe();
    const bare = http.expectOne((r) => r.url === base);
    expect(bare.request.method).toBe('GET');
    expect(bare.request.params.get('from')).toBe('2026-09-28');
    expect(bare.request.params.get('to')).toBe('2026-11-01');
    expect(bare.request.params.has('mine')).toBe(false);
    expect(bare.request.params.has('types')).toBe(false);
    expect(bare.request.params.get('timeZone')).toBe(Intl.DateTimeFormat().resolvedOptions().timeZone);
    bare.flush({});

    service.events({ from: '2026-10-12', to: '2026-10-18', mine: true, types: [CalendarEventKindConstants.Interview, CalendarEventKindConstants.Submittal] }).subscribe();
    const scoped = http.expectOne((r) => r.url === base);
    expect(scoped.request.params.get('mine')).toBe('true');
    expect(scoped.request.params.get('types')).toBe('Interview,Submittal');
    scoped.flush({});
  });

  it('reads the unscheduled list, for everyone or for mine', () => {
    service.unscheduled().subscribe();
    const everyone = http.expectOne((r) => r.url === `${base}/unscheduled`);
    expect(everyone.request.params.has('mine')).toBe(false);
    everyone.flush({});

    service.unscheduled(true).subscribe();
    const mine = http.expectOne((r) => r.url === `${base}/unscheduled`);
    expect(mine.request.params.get('mine')).toBe('true');
    mine.flush({});
  });
});
