import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { SubmittalStatusConstants } from '../../api/models/submittal-status-constants';
import { SubmittalService } from './submittal.service';

describe('SubmittalService', () => {
  const base = `${environment.apiBaseUrl}/tickets/t1/submittals`;
  let service: SubmittalService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(SubmittalService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('gets the ticket\'s submittals', () => {
    let result: unknown;
    service.get('t1').subscribe((r) => (result = r));
    const req = http.expectOne(base);
    expect(req.request.method).toBe('GET');
    req.flush({ ticketId: 't1', canViewRates: false, items: [] });
    expect(result).toEqual({ ticketId: 't1', canViewRates: false, items: [] });
  });

  it('asks whether the candidate was already submitted to the client (Chunk 58c)', () => {
    let result: unknown;
    service.duplicates('t1').subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/duplicates`);
    expect(req.request.method).toBe('GET');
    req.flush({ ticketId: 't1', ownershipDays: 90, blockDuplicates: false, isBlocked: false, items: [] });
    expect(result).toEqual({ ticketId: 't1', ownershipDays: 90, blockDuplicates: false, isBlocked: false, items: [] });
  });

  it('records a submittal with a POST of the details', () => {
    service.create('t1', { clientContactId: 'cc1', note: 'hi' }).subscribe();
    const req = http.expectOne(base);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ clientContactId: 'cc1', note: 'hi' });
    req.flush({});
  });

  it('writes the client\'s answer with a PUT to the status route', () => {
    service.updateStatus('t1', 's9', { status: SubmittalStatusConstants.Accepted, responseNote: 'yes' }).subscribe();
    const req = http.expectOne(`${base}/s9/status`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body).toEqual({ status: 'Accepted', responseNote: 'yes' });
    req.flush({});
  });

  it('lists submittals across jobs, sending only the filters that are set', () => {
    service.list({ mine: true, awaiting: true, noReply: false, status: SubmittalStatusConstants.ClientReviewing, clientId: 'c1', from: '2026-10-05T00:00:00.000Z', to: '2026-10-12T00:00:00.000Z', search: ' ortiz ', pageNumber: 2, pageSize: 20 }).subscribe();
    const req = http.expectOne((r) => r.url === `${environment.apiBaseUrl}/submittals`);
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('Mine')).toBe('true');
    expect(req.request.params.get('Awaiting')).toBe('true');
    expect(req.request.params.has('NoReply')).toBe(false);
    expect(req.request.params.get('Status')).toBe('ClientReviewing');
    expect(req.request.params.get('ClientId')).toBe('c1');
    expect(req.request.params.get('From')).toBe('2026-10-05T00:00:00.000Z');
    expect(req.request.params.get('To')).toBe('2026-10-12T00:00:00.000Z');
    expect(req.request.params.get('Search')).toBe('ortiz');
    expect(req.request.params.get('PageNumber')).toBe('2');
    expect(req.request.params.get('PageSize')).toBe('20');
    req.flush({ items: [], pageNumber: 2, pageSize: 20, totalItems: 0, totalPages: 0 });
  });

  it('sends no parameters for an empty query', () => {
    service.list().subscribe();
    const req = http.expectOne((r) => r.url === `${environment.apiBaseUrl}/submittals`);
    expect(req.request.params.keys()).toEqual([]);
    req.flush({ items: [], pageNumber: 1, pageSize: 10, totalItems: 0, totalPages: 0 });
  });
});
