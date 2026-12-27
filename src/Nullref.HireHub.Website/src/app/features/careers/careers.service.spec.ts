import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { CareersService } from './careers.service';

describe('CareersService', () => {
  let service: CareersService;
  let http: HttpTestingController;
  const base = `${environment.apiBaseUrl}/public/acme`;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(CareersService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('listJobs unwraps the items envelope', () => {
    const items = [{ id: 'j1', title: 'Dev', location: null, postedAt: null }];
    let result: unknown;
    service.listJobs('acme').subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/jobs`);
    expect(req.request.method).toBe('GET');
    req.flush({ items });
    expect(result).toEqual(items);
  });

  it('getJob requests the job by id', () => {
    let result: unknown;
    service.getJob('acme', 'j1').subscribe((r) => (result = r));
    const job = { id: 'j1', title: 'Dev' };
    http.expectOne(`${base}/jobs/j1`).flush(job);
    expect(result).toEqual(job);
  });

  it('getCompany requests the company branding', () => {
    let result: unknown;
    service.getCompany('acme').subscribe((r) => (result = r));
    const company = { name: 'Acme' };
    http.expectOne(`${base}/company`).flush(company);
    expect(result).toEqual(company);
  });

  it('propagates HTTP errors', () => {
    let status = 0;
    service.getJob('acme', 'missing').subscribe({ error: (e) => (status = e.status) });
    http.expectOne(`${base}/jobs/missing`).flush(null, { status: 404, statusText: 'Not Found' });
    expect(status).toBe(404);
  });
});
