import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { IntegrationClientService } from './integration-client.service';

describe('IntegrationClientService', () => {
  const base = `${environment.apiBaseUrl}/integration-clients`;
  let service: IntegrationClientService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(IntegrationClientService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list unwraps the items envelope', () => {
    let result: unknown;
    service.list().subscribe((r) => (result = r));
    const req = http.expectOne(base);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: '1' }] });
    expect(result).toEqual([{ id: '1' }]);
  });

  it('create POSTs the model', () => {
    const model = { name: 'Acme', slug: 'acme', sourceLabel: 'Acme Jobs', canReadPostings: false };
    let result: unknown;
    service.create(model).subscribe((r) => (result = r));
    const req = http.expectOne(base);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual(model);
    req.flush({ id: '1', ...model });
    expect(result).toEqual({ id: '1', ...model });
  });

  it('create surfaces a 409 slug_taken to the caller', () => {
    let error: { status: number; error: { code: string } } | undefined;
    service.create({ name: 'A', slug: 'a', sourceLabel: 'A', canReadPostings: false }).subscribe({ error: (e) => (error = e) });
    http.expectOne(base).flush({ code: 'slug_taken' }, { status: 409, statusText: 'Conflict' });
    expect(error?.status).toBe(409);
    expect(error?.error.code).toBe('slug_taken');
  });

  it('update PUTs by id', () => {
    service.update('c1', { name: 'Acme', sourceLabel: 'Acme Jobs', canReadPostings: false }).subscribe();
    const req = http.expectOne(`${base}/c1`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ name: 'Acme', sourceLabel: 'Acme Jobs', canReadPostings: false });
    req.flush({});
  });

  it('deactivate and activate POST without a body', () => {
    service.deactivate('c1').subscribe();
    const off = http.expectOne(`${base}/c1/deactivate`);
    expect(off.request.method).toBe('POST');
    expect(off.request.body).toBeNull();
    off.flush({});

    service.activate('c1').subscribe();
    const on = http.expectOne(`${base}/c1/activate`);
    expect(on.request.method).toBe('POST');
    expect(on.request.body).toBeNull();
    on.flush({});
  });
});
