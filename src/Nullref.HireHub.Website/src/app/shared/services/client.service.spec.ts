import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { ClientKindConstants } from '../../api/models/client-kind-constants';
import { ClientService } from './client.service';

describe('ClientService', () => {
  const base = `${environment.apiBaseUrl}/clients`;
  let service: ClientService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(ClientService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('lists a page of clients with the search, paging and retired switch as query parameters', () => {
    service.list({ search: ' Mercy ', includeInactive: true, pageNumber: 2, pageSize: 20 }).subscribe();
    const req = http.expectOne((r) => r.url === base);
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('Search')).toBe('Mercy');
    expect(req.request.params.get('IncludeInactive')).toBe('true');
    expect(req.request.params.get('PageNumber')).toBe('2');
    expect(req.request.params.get('PageSize')).toBe('20');
    req.flush({ items: [] });
  });

  it('leaves the search out when it is blank and hides retired clients by default', () => {
    service.list({ search: '  ' }).subscribe();
    const req = http.expectOne((r) => r.url === base);
    expect(req.request.params.has('Search')).toBe(false);
    expect(req.request.params.get('IncludeInactive')).toBe('false');
    req.flush({ items: [] });
  });

  it('creates and updates a client', () => {
    const model = { name: 'Mercy', kind: ClientKindConstants.HealthSystem, isActive: true };
    service.create(model).subscribe();
    let req = http.expectOne(base);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual(model);
    req.flush({});

    service.update('c1', model).subscribe();
    req = http.expectOne(`${base}/c1`);
    expect(req.request.method).toBe('PUT');
    req.flush({});
  });

  it('unwraps the facility list of every client for the picker', () => {
    let result: unknown;
    service.allFacilities().subscribe((r) => (result = r));
    const req = http.expectOne((r) => r.url === `${base}/facilities`);
    expect(req.request.params.get('includeInactive')).toBe('false');
    req.flush({ items: [{ id: 'f1' }] });
    expect(result).toEqual([{ id: 'f1' }]);
  });

  it('reads and writes the facilities of one client', () => {
    let result: unknown;
    service.facilities('c1', true).subscribe((r) => (result = r));
    let req = http.expectOne((r) => r.url === `${base}/c1/facilities`);
    expect(req.request.params.get('includeInactive')).toBe('true');
    req.flush({ items: [{ id: 'f1' }] });
    expect(result).toEqual([{ id: 'f1' }]);

    service.createFacility('c1', { name: 'North', isActive: true }).subscribe();
    req = http.expectOne(`${base}/c1/facilities`);
    expect(req.request.method).toBe('POST');
    req.flush({});

    service.updateFacility('c1', 'f1', { name: 'North', isActive: false }).subscribe();
    req = http.expectOne(`${base}/c1/facilities/f1`);
    expect(req.request.method).toBe('PUT');
    req.flush({});
  });

  it('reads and writes the contacts of one client', () => {
    let result: unknown;
    service.contacts('c1').subscribe((r) => (result = r));
    let req = http.expectOne((r) => r.url === `${base}/c1/contacts`);
    req.flush({ items: [{ id: 'k1' }] });
    expect(result).toEqual([{ id: 'k1' }]);

    const model = { firstName: 'Ann', lastName: 'Lee', role: 'HiringManager', isPrimary: true, isActive: true } as never;
    service.createContact('c1', model).subscribe();
    req = http.expectOne(`${base}/c1/contacts`);
    expect(req.request.method).toBe('POST');
    req.flush({});

    service.updateContact('c1', 'k1', model).subscribe();
    req = http.expectOne(`${base}/c1/contacts/k1`);
    expect(req.request.method).toBe('PUT');
    req.flush({});
  });
});
