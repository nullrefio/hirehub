import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { ScorecardSubmissionService } from './scorecard-submission.service';

describe('ScorecardSubmissionService', () => {
  const base = environment.apiBaseUrl;
  let service: ScorecardSubmissionService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(ScorecardSubmissionService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list unwraps items', () => {
    let result: unknown;
    service.list('k1').subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/interview-kits/k1/submissions`);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: 's1' }] });
    expect(result).toEqual([{ id: 's1' }]);
  });

  it('getMine returns a bare submission', () => {
    let result: unknown;
    service.getMine('k1').subscribe((r) => (result = r));
    http.expectOne(`${base}/interview-kits/k1/submissions/mine`).flush({ id: 's1' });
    expect(result).toEqual({ id: 's1' });
  });

  it('saveMine PUTs the payload', () => {
    service.saveMine('k1', { notes: 'n' } as never).subscribe();
    const req = http.expectOne(`${base}/interview-kits/k1/submissions/mine`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ notes: 'n' });
    req.flush({});
  });

  it('submitMine POSTs an empty body', () => {
    service.submitMine('k1').subscribe();
    const req = http.expectOne(`${base}/interview-kits/k1/submissions/mine/submit`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({});
    req.flush({});
  });

  it('getMine propagates a 404', () => {
    let status = 0;
    service.getMine('k1').subscribe({ error: (e) => (status = e.status) });
    http.expectOne(`${base}/interview-kits/k1/submissions/mine`).flush('', { status: 404, statusText: 'NF' });
    expect(status).toBe(404);
  });
});
