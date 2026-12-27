import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { OfferLetterTemplateService } from './offer-letter-template.service';

describe('OfferLetterTemplateService', () => {
  const base = `${environment.apiBaseUrl}/offer-letter-templates`;
  let service: OfferLetterTemplateService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(OfferLetterTemplateService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list unwraps the items envelope', () => {
    let result: unknown;
    service.list().subscribe((r) => (result = r));
    const req = http.expectOne(base);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: 'a' }, { id: 'b' }] });
    expect(result).toEqual([{ id: 'a' }, { id: 'b' }]);
  });

  it('list propagates errors', () => {
    let status = 0;
    service.list().subscribe({ error: (e) => (status = e.status) });
    http.expectOne(base).flush('x', { status: 403, statusText: 'Forbidden' });
    expect(status).toBe(403);
  });

  it('get returns a single bare item', () => {
    let result: unknown;
    service.get('x1').subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/x1`);
    expect(req.request.method).toBe('GET');
    req.flush({ id: 'x1' });
    expect(result).toEqual({ id: 'x1' });
  });

  it('create POSTs the payload', () => {
    const payload = { name: 'n' } as never;
    service.create(payload).subscribe();
    const req = http.expectOne(base);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ name: 'n' });
    req.flush({});
  });

  it('update PUTs the payload to the id route', () => {
    service.update('x1', { name: 'n2' } as never).subscribe();
    const req = http.expectOne(`${base}/x1`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ name: 'n2' });
    req.flush({});
  });

  it('delete DELETEs the id route', () => {
    service.delete('x1').subscribe();
    const req = http.expectOne(`${base}/x1`);
    expect(req.request.method).toBe('DELETE');
    req.flush(null);
  });
});
