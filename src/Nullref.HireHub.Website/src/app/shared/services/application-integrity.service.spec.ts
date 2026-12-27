import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { ApplicationIntegrityService } from './application-integrity.service';

describe('ApplicationIntegrityService', () => {
  const base = environment.apiBaseUrl;
  let service: ApplicationIntegrityService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(ApplicationIntegrityService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list unwraps the items envelope', () => {
    let result: unknown;
    service.list().subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/application-integrity/blocklist`);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: '1' }] });
    expect(result).toEqual([{ id: '1' }]);
  });

  it('add POSTs the payload', () => {
    service.add({ type: 'Email', value: 'a@b.c' } as never).subscribe();
    const req = http.expectOne(`${base}/application-integrity/blocklist`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ type: 'Email', value: 'a@b.c' });
    req.flush({});
  });

  it('add surfaces a 409 duplicate to the caller', () => {
    let status = 0;
    service.add({} as never).subscribe({ error: (e) => (status = e.status) });
    http
      .expectOne(`${base}/application-integrity/blocklist`)
      .flush({ error: 'dup' }, { status: 409, statusText: 'Conflict' });
    expect(status).toBe(409);
  });

  it('remove DELETEs by id', () => {
    service.remove('e1').subscribe();
    const req = http.expectOne(`${base}/application-integrity/blocklist/e1`);
    expect(req.request.method).toBe('DELETE');
    req.flush(null);
  });
});
