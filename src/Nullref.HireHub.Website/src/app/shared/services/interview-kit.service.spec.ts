import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { InterviewKitService } from './interview-kit.service';

describe('InterviewKitService', () => {
  const base = environment.apiBaseUrl;
  let service: InterviewKitService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(InterviewKitService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('get / create / update use the panel kit route', () => {
    service.get('p1').subscribe();
    let req = http.expectOne(`${base}/interview-panels/p1/kit`);
    expect(req.request.method).toBe('GET');
    req.flush({});

    service.create('p1', { x: 1 } as never).subscribe();
    req = http.expectOne(`${base}/interview-panels/p1/kit`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ x: 1 });
    req.flush({});

    service.update('p1', { x: 2 } as never).subscribe();
    req = http.expectOne(`${base}/interview-panels/p1/kit`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ x: 2 });
    req.flush({});
  });

  it('getCoverage unwraps items and omits excludeInterviewKitId when unset', () => {
    let result: unknown;
    service.getCoverage('t1').subscribe((r) => (result = r));
    const req = http.expectOne((r) => r.url === `${base}/tickets/t1/scorecard-attribute-coverage`);
    expect(req.request.params.has('excludeInterviewKitId')).toBe(false);
    req.flush({ items: [{ attributeId: 'a' }] });
    expect(result).toEqual([{ attributeId: 'a' }]);
  });

  it('getCoverage sends excludeInterviewKitId when provided', () => {
    service.getCoverage('t1', 'k1').subscribe();
    const req = http.expectOne((r) => r.url === `${base}/tickets/t1/scorecard-attribute-coverage`);
    expect(req.request.params.get('excludeInterviewKitId')).toBe('k1');
    req.flush({ items: [] });
  });

  it('get propagates a 404', () => {
    let status = 0;
    service.get('p1').subscribe({ error: (e) => (status = e.status) });
    http.expectOne(`${base}/interview-panels/p1/kit`).flush('', { status: 404, statusText: 'NF' });
    expect(status).toBe(404);
  });
});
