import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { JobKickoffService } from './job-kickoff.service';

describe('JobKickoffService', () => {
  const base = environment.apiBaseUrl;
  let service: JobKickoffService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(JobKickoffService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('get / create / update use the kickoff route', () => {
    service.get('j1').subscribe();
    let req = http.expectOne(`${base}/jobs/j1/kickoff`);
    expect(req.request.method).toBe('GET');
    req.flush({});

    service.create('j1', { a: 1 } as never).subscribe();
    req = http.expectOne(`${base}/jobs/j1/kickoff`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ a: 1 });
    req.flush({});

    service.update('j1', { a: 2 } as never).subscribe();
    req = http.expectOne(`${base}/jobs/j1/kickoff`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ a: 2 });
    req.flush({});
  });

  it.each([
    ['signAsHiringManager', 'sign-hiring-manager'],
    ['signAsRecruiter', 'sign-recruiter'],
    ['signAsCoordinator', 'sign-coordinator'],
  ] as const)('%s POSTs an empty body to %s', (method, seg) => {
    service[method]('j1').subscribe();
    const req = http.expectOne(`${base}/jobs/j1/kickoff/${seg}`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({});
    req.flush({});
  });

  it('get propagates a 404 (no kickoff yet)', () => {
    let status = 0;
    service.get('j1').subscribe({ error: (e) => (status = e.status) });
    http.expectOne(`${base}/jobs/j1/kickoff`).flush('', { status: 404, statusText: 'NF' });
    expect(status).toBe(404);
  });
});
