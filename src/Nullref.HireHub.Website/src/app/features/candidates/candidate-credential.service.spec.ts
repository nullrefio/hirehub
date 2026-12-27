import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { CandidateCredentialService } from './candidate-credential.service';

describe('CandidateCredentialService', () => {
  let service: CandidateCredentialService;
  let http: HttpTestingController;
  const base = `${environment.apiBaseUrl}/candidates/c1/credentials`;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(CandidateCredentialService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list flattens the ListItemsModel', () => {
    let got: unknown;
    service.list('c1').subscribe((items) => (got = items));
    const req = http.expectOne(base);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: 'x' }] });
    expect(got).toEqual([{ id: 'x' }]);
  });

  it('licenceStates reads the licence map of the candidate', () => {
    let got: unknown;
    service.licenceStates('c1').subscribe((m) => (got = m));
    const req = http.expectOne(`${environment.apiBaseUrl}/candidates/c1/licence-states`);
    expect(req.request.method).toBe('GET');
    req.flush({ candidateId: 'c1', states: [] });
    expect(got).toEqual({ candidateId: 'c1', states: [] });
  });

  it('get reads one credential', () => {
    service.get('c1', 'k1').subscribe();
    const req = http.expectOne(`${base}/k1`);
    expect(req.request.method).toBe('GET');
    req.flush({ id: 'k1' });
  });

  it('file requests a blob', () => {
    service.file('c1', 'k1').subscribe();
    const req = http.expectOne(`${base}/k1/file`);
    expect(req.request.method).toBe('GET');
    expect(req.request.responseType).toBe('blob');
    req.flush(new Blob(['x']));
  });

  it('verify posts an empty body', () => {
    service.verify('c1', 'k1').subscribe();
    const req = http.expectOne(`${base}/k1/verify`);
    expect(req.request.method).toBe('POST');
    req.flush({ id: 'k1' });
  });

  it('reject posts the reason', () => {
    service.reject('c1', 'k1', 'Blurry').subscribe();
    const req = http.expectOne(`${base}/k1/reject`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ reason: 'Blurry' });
    req.flush({ id: 'k1' });
  });
});
