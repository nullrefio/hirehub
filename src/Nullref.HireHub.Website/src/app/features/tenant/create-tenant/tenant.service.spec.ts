import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../../environments/environment';
import { TenantService } from './tenant.service';

describe('TenantService', () => {
  let service: TenantService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(TenantService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('POSTs the request to /tenants and returns the response', () => {
    const body = {
      tenantName: 'A',
      companyName: 'A',
      adminFirstName: 'B',
      adminLastName: 'C',
      adminEmail: 'b@a.io',
      adminPassword: 'password123',
    };
    let result: unknown;
    service.createTenant(body).subscribe((r) => (result = r));
    const req = http.expectOne(`${environment.apiBaseUrl}/tenants`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual(body);
    req.flush({ tenantId: 't1' });
    expect(result).toEqual({ tenantId: 't1' });
  });
});
