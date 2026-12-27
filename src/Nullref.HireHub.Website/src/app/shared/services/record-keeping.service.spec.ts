import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { RecordKeepingService } from './record-keeping.service';

describe('RecordKeepingService', () => {
  const base = environment.apiBaseUrl;
  let service: RecordKeepingService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(RecordKeepingService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  const rk = `${base}/record-keeping`;

  it('openHold POSTs the payload', () => {
    service.openHold({ scope: 'Job' } as never).subscribe();
    const req = http.expectOne(`${rk}/legal-holds`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ scope: 'Job' });
    req.flush({});
  });

  it('closeHold POSTs an empty body to the close route', () => {
    service.closeHold('h1').subscribe();
    const req = http.expectOne(`${rk}/legal-holds/h1/close`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({});
    req.flush({});
  });

  it('listHolds unwraps items and sends no params by default', () => {
    let result: unknown;
    service.listHolds().subscribe((r) => (result = r));
    const req = http.expectOne((r) => r.url === `${rk}/legal-holds`);
    expect(req.request.params.keys()).toEqual([]);
    req.flush({ items: [{ id: 'h1' }] });
    expect(result).toEqual([{ id: 'h1' }]);
  });

  it('listHolds sends scope and scopeId when provided', () => {
    service.listHolds('Ticket' as never, 't1').subscribe();
    const req = http.expectOne((r) => r.url === `${rk}/legal-holds`);
    expect(req.request.params.get('scope')).toBe('Ticket');
    expect(req.request.params.get('scopeId')).toBe('t1');
    req.flush({ items: [] });
  });

  it('setRetentionPolicy POSTs the payload', () => {
    service.setRetentionPolicy({ retentionDays: 30 } as never).subscribe();
    const req = http.expectOne(`${rk}/retention-policies`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ retentionDays: 30 });
    req.flush({});
  });

  it('getCurrentRetentionPolicy returns a bare policy, or null', () => {
    const results: unknown[] = [];
    service.getCurrentRetentionPolicy('Candidate' as never).subscribe((r) => results.push(r));
    http.expectOne(`${rk}/retention-policies/Candidate`).flush({ id: 'rp' });
    service.getCurrentRetentionPolicy('Candidate' as never).subscribe((r) => results.push(r));
    http.expectOne(`${rk}/retention-policies/Candidate`).flush(null);
    expect(results).toEqual([{ id: 'rp' }, null]);
  });

  it('getRetentionPolicyHistory unwraps items', () => {
    let result: unknown;
    service.getRetentionPolicyHistory('Candidate' as never).subscribe((r) => (result = r));
    http.expectOne(`${rk}/retention-policies/Candidate/history`).flush({ items: [{ id: 'a' }] });
    expect(result).toEqual([{ id: 'a' }]);
  });

  it('getComparablePositions sends jobId and asOfDate and unwraps items', () => {
    let result: unknown;
    service.getComparablePositions('j1', '2026-01-02').subscribe((r) => (result = r));
    const req = http.expectOne((r) => r.url === `${rk}/comparable-positions`);
    expect(req.request.params.get('jobId')).toBe('j1');
    expect(req.request.params.get('asOfDate')).toBe('2026-01-02');
    req.flush({ items: [{ id: 'c' }] });
    expect(result).toEqual([{ id: 'c' }]);
  });

  it('propagates server errors', () => {
    let status = 0;
    service.closeHold('h1').subscribe({ error: (e) => (status = e.status) });
    http.expectOne(`${rk}/legal-holds/h1/close`).flush('', { status: 409, statusText: 'C' });
    expect(status).toBe(409);
  });
});
