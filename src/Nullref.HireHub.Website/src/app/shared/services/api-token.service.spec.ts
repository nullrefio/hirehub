import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { ApiTokenService } from './api-token.service';

describe('ApiTokenService', () => {
  const base = environment.apiBaseUrl;
  let service: ApiTokenService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(ApiTokenService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list unwraps the items envelope', () => {
    let result: unknown;
    service.list().subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/api-tokens`);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: '1' }] });
    expect(result).toEqual([{ id: '1' }]);
  });

  it('create POSTs the model and returns the created token', () => {
    let result: unknown;
    service.create({ name: 'Board', neverExpires: true, integrationClientId: 'c1' }).subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/api-tokens`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ name: 'Board', neverExpires: true, integrationClientId: 'c1' });
    req.flush({ token: 'secret', apiToken: { id: '1' } });
    expect(result).toEqual({ token: 'secret', apiToken: { id: '1' } });
  });

  it('create surfaces a 422 to the caller', () => {
    let status = 0;
    service.create({ name: '', neverExpires: false, integrationClientId: '' }).subscribe({ error: (e) => (status = e.status) });
    http.expectOne(`${base}/api-tokens`).flush({}, { status: 422, statusText: 'Unprocessable' });
    expect(status).toBe(422);
  });

  it('delete DELETEs by id', () => {
    service.delete('t1').subscribe();
    const req = http.expectOne(`${base}/api-tokens/t1`);
    expect(req.request.method).toBe('DELETE');
    req.flush(null, { status: 204, statusText: 'No Content' });
  });
});
