import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../../environments/environment';
import { CompanyService } from './company.service';

describe('CompanyService', () => {
  const url = `${environment.apiBaseUrl}/company`;
  let service: CompanyService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(CompanyService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('get returns the bare company', () => {
    let result: unknown;
    service.get().subscribe((r) => (result = r));
    const req = http.expectOne(url);
    expect(req.request.method).toBe('GET');
    req.flush({ id: 'c' });
    expect(result).toEqual({ id: 'c' });
  });

  it('update PUTs the company', () => {
    service.update({ id: 'c', name: 'n' } as never).subscribe();
    const req = http.expectOne(url);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ id: 'c', name: 'n' });
    req.flush({});
  });
});
