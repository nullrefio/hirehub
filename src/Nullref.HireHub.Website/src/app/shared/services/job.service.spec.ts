import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { JobEventTypeConstants } from '../../api/models/job-event-type-constants';
import { JobService } from './job.service';

describe('JobService', () => {
  const base = environment.apiBaseUrl;
  let service: JobService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(JobService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list unwraps the items envelope', () => {
    let result: unknown;
    service.list().subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/jobs`);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: 'j1' }] });
    expect(result).toEqual([{ id: 'j1' }]);
  });

  it('get returns a bare job', () => {
    let result: unknown;
    service.get('j1').subscribe((r) => (result = r));
    http.expectOne(`${base}/jobs/j1`).flush({ id: 'j1' });
    expect(result).toEqual({ id: 'j1' });
  });

  it('create POSTs and update PUTs the payload', () => {
    service.create({ title: 't' } as never).subscribe();
    let req = http.expectOne(`${base}/jobs`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ title: 't' });
    req.flush({});

    service.update('j1', { title: 'u' } as never).subscribe();
    req = http.expectOne(`${base}/jobs/j1`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ title: 'u' });
    req.flush({});
  });

  it('getPostingHistory unwraps the items envelope', () => {
    let result: unknown;
    service.getPostingHistory('j1').subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/jobs/j1/posting-history`);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: 's1' }] });
    expect(result).toEqual([{ id: 's1' }]);
  });

  it('templates unwraps the items envelope (Chunk 48)', () => {
    let result: unknown;
    service.templates().subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/jobs/templates`);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ key: 'k' }] });
    expect(result).toEqual([{ key: 'k' }]);
  });

  it('recordEvent POSTs the event type and a null note by default', () => {
    service.recordEvent('j1', JobEventTypeConstants.Posted).subscribe();
    let req = http.expectOne(`${base}/jobs/j1/events`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ eventType: 'Posted', note: null });
    req.flush({ id: 'j1' });

    service.recordEvent('j1', JobEventTypeConstants.Opened, 'n').subscribe();
    req = http.expectOne(`${base}/jobs/j1/events`);
    expect(req.request.body).toEqual({ eventType: 'Opened', note: 'n' });
    req.flush({ id: 'j1' });
  });
});
