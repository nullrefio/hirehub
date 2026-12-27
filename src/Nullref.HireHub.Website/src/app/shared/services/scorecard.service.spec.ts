import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { ScorecardService } from './scorecard.service';

describe('ScorecardService', () => {
  const base = environment.apiBaseUrl;
  let service: ScorecardService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(ScorecardService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  const sc = `${base}/jobs/j1/scorecard`;

  it('get fetches the job scorecard', () => {
    service.get('j1').subscribe();
    const req = http.expectOne(sc);
    expect(req.request.method).toBe('GET');
    req.flush({});
  });

  it('create POSTs and update PUTs the scorecard', () => {
    service.create('j1', { name: 'a' } as never).subscribe();
    let req = http.expectOne(sc);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ name: 'a' });
    req.flush({});

    service.update('j1', { name: 'b' } as never).subscribe();
    req = http.expectOne(sc);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ name: 'b' });
    req.flush({});
  });

  it('category methods hit the category routes', () => {
    service.addCategory('j1', { name: 'c' } as never).subscribe();
    let req = http.expectOne(`${sc}/categories`);
    expect(req.request.method).toBe('POST');
    req.flush({});

    service.updateCategory('j1', 'c1', { name: 'd' } as never).subscribe();
    req = http.expectOne(`${sc}/categories/c1`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ name: 'd' });
    req.flush({});

    service.deleteCategory('j1', 'c1').subscribe();
    req = http.expectOne(`${sc}/categories/c1`);
    expect(req.request.method).toBe('DELETE');
    req.flush(null);
  });

  it('attribute methods hit the attribute routes', () => {
    service.addAttribute('j1', 'c1', { name: 'a' } as never).subscribe();
    let req = http.expectOne(`${sc}/categories/c1/attributes`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ name: 'a' });
    req.flush({});

    service.updateAttribute('j1', 'a1', { name: 'b' } as never).subscribe();
    req = http.expectOne(`${sc}/attributes/a1`);
    expect(req.request.method).toBe('PUT');
    req.flush({});

    service.deleteAttribute('j1', 'a1').subscribe();
    req = http.expectOne(`${sc}/attributes/a1`);
    expect(req.request.method).toBe('DELETE');
    req.flush(null);
  });

  it('get propagates a 404 (no scorecard yet)', () => {
    let status = 0;
    service.get('j1').subscribe({ error: (e) => (status = e.status) });
    http.expectOne(sc).flush('', { status: 404, statusText: 'NF' });
    expect(status).toBe(404);
  });
});
