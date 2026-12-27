import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { JobRoleActorService } from './job-role-actor.service';

describe('JobRoleActorService', () => {
  const base = environment.apiBaseUrl;
  let service: JobRoleActorService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(JobRoleActorService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list unwraps the items envelope', () => {
    let result: unknown;
    service.list('j1').subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/jobs/j1/actors`);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ userId: 'u1' }] });
    expect(result).toEqual([{ userId: 'u1' }]);
  });

  it('list propagates a 403', () => {
    let status = 0;
    service.list('j1').subscribe({ error: (e) => (status = e.status) });
    http.expectOne(`${base}/jobs/j1/actors`).flush('', { status: 403, statusText: 'F' });
    expect(status).toBe(403);
  });
});
