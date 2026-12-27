import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { CandidateService } from './candidate.service';

describe('CandidateService', () => {
  const base = environment.apiBaseUrl;
  let service: CandidateService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(CandidateService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('list sends default paging without optional params', () => {
    service.list().subscribe();
    const req = http.expectOne((r) => r.url === `${base}/candidates`);
    expect(req.request.params.get('pageNumber')).toBe('1');
    expect(req.request.params.get('pageSize')).toBe('10');
    expect(req.request.params.has('search')).toBe(false);
    expect(req.request.params.has('inTalentPoolOnly')).toBe(false);
    req.flush({});
  });

  it('list sends search and inTalentPoolOnly only when set/true', () => {
    service.list('ann', 2, 50, true).subscribe();
    let req = http.expectOne((r) => r.url === `${base}/candidates`);
    expect(req.request.params.get('search')).toBe('ann');
    expect(req.request.params.get('pageNumber')).toBe('2');
    expect(req.request.params.get('pageSize')).toBe('50');
    expect(req.request.params.get('inTalentPoolOnly')).toBe('true');
    req.flush({});

    service.list('', 1, 25, false).subscribe();
    req = http.expectOne((r) => r.url === `${base}/candidates`);
    expect(req.request.params.has('search')).toBe(false);
    expect(req.request.params.has('inTalentPoolOnly')).toBe(false);
    req.flush({});
  });

  it('list sends licensedIn only when set (Chunk 53c), and listAllMatching keeps it on every page', () => {
    service.list(undefined, 1, 25, false, 'OR,WA').subscribe();
    let req = http.expectOne((r) => r.url === `${base}/candidates`);
    expect(req.request.params.get('licensedIn')).toBe('OR,WA');
    req.flush({});

    service.list().subscribe();
    req = http.expectOne((r) => r.url === `${base}/candidates`);
    expect(req.request.params.has('licensedIn')).toBe(false);
    req.flush({});

    service.listAllMatching(undefined, false, 2, 'TX').subscribe();
    for (const n of [1, 2]) {
      const page = http.expectOne((r) => r.url === `${base}/candidates` && r.params.get('pageNumber') === String(n));
      expect(page.request.params.get('licensedIn')).toBe('TX');
      page.flush({ items: [], totalItems: 3, pageNumber: n, pageSize: 2, totalPages: 2 });
    }
  });

  it('list sends the radius search only when an origin is set (Chunk 68c), and listAllMatching keeps it on every page', () => {
    service.list(undefined, 1, 25, false, undefined, undefined, { nearFacilityId: 'f1', withinMiles: 50 }).subscribe();
    let req = http.expectOne((r) => r.url === `${base}/candidates`);
    expect([req.request.params.get('nearFacilityId'), req.request.params.get('nearZip'), req.request.params.get('withinMiles')]).toEqual(['f1', null, '50']);
    req.flush({});

    service.list(undefined, 1, 25, false, undefined, undefined, { nearZip: '97201', withinMiles: 25 }).subscribe();
    req = http.expectOne((r) => r.url === `${base}/candidates`);
    expect([req.request.params.get('nearFacilityId'), req.request.params.get('nearZip'), req.request.params.get('withinMiles')]).toEqual([null, '97201', '25']);
    req.flush({});

    service.list(undefined, 1, 25, false, undefined, undefined, { withinMiles: 25 }).subscribe();
    req = http.expectOne((r) => r.url === `${base}/candidates`);
    expect(req.request.params.has('withinMiles')).toBe(false);
    req.flush({});

    service.listAllMatching(undefined, false, 2, undefined, undefined, { nearZip: '97201', withinMiles: 100 }).subscribe();
    for (const n of [1, 2]) {
      const pg = http.expectOne((r) => r.url === `${base}/candidates` && r.params.get('pageNumber') === String(n));
      expect(pg.request.params.get('nearZip')).toBe('97201');
      pg.flush({ items: [], totalItems: 3, pageNumber: n, pageSize: 2, totalPages: 2 });
    }
  });

  it('list sends the bench filters only when set (Chunk 66a), and listAllMatching keeps them on every page', () => {
    service.list(undefined, 1, 25, false, undefined, { availableWithinDays: 30, specialty: 'ICU', benchState: 'TX' }).subscribe();
    let req = http.expectOne((r) => r.url === `${base}/candidates`);
    expect([req.request.params.get('availableWithinDays'), req.request.params.get('specialty'), req.request.params.get('benchState')]).toEqual(['30', 'ICU', 'TX']);
    req.flush({});

    service.list(undefined, 1, 25, false, undefined, { availableWithinDays: 14 }).subscribe();
    req = http.expectOne((r) => r.url === `${base}/candidates`);
    expect(req.request.params.get('availableWithinDays')).toBe('14');
    expect(req.request.params.has('specialty')).toBe(false);
    expect(req.request.params.has('benchState')).toBe(false);
    req.flush({});

    service.list().subscribe();
    req = http.expectOne((r) => r.url === `${base}/candidates`);
    expect(req.request.params.has('availableWithinDays')).toBe(false);
    req.flush({});

    service.listAllMatching(undefined, false, 2, undefined, { availableWithinDays: 60, benchState: 'unknown' }).subscribe();
    for (const n of [1, 2]) {
      const page = http.expectOne((r) => r.url === `${base}/candidates` && r.params.get('pageNumber') === String(n));
      expect(page.request.params.get('benchState')).toBe('unknown');
      page.flush({ items: [], totalItems: 3, pageNumber: n, pageSize: 2, totalPages: 2 });
    }
  });

  it('get fetches by id', () => {
    service.get('c1').subscribe();
    const req = http.expectOne(`${base}/candidates/c1`);
    expect(req.request.method).toBe('GET');
    req.flush({});
  });

  it('listAll pulls one page of 1000', () => {
    service.listAll().subscribe();
    const req = http.expectOne((r) => r.url === `${base}/candidates`);
    expect(req.request.params.get('pageSize')).toBe('1000');
    expect(req.request.params.get('pageNumber')).toBe('1');
    req.flush({});
  });

  it('listAllMatching walks every page with the same filters and concatenates the items', () => {
    let result: { id: string }[] = [];
    service.listAllMatching('ann', true, 2).subscribe((r) => (result = r as { id: string }[]));
    for (const [n, ids] of [[1, ['a', 'b']], [2, ['c', 'd']], [3, ['e']]] as [number, string[]][]) {
      const req = http.expectOne((r) => r.url === `${base}/candidates` && r.params.get('pageNumber') === String(n));
      expect(req.request.params.get('pageSize')).toBe('2');
      expect(req.request.params.get('search')).toBe('ann');
      expect(req.request.params.get('inTalentPoolOnly')).toBe('true');
      req.flush({ items: ids.map((id) => ({ id })), totalItems: 5, pageNumber: n, pageSize: 2, totalPages: 3 });
    }
    expect(result.map((c) => c.id)).toEqual(['a', 'b', 'c', 'd', 'e']);
  });

  it('listAllMatching makes a single request when there is one page (or none)', () => {
    let result: unknown[] | undefined;
    service.listAllMatching().subscribe((r) => (result = r));
    http.expectOne((r) => r.url === `${base}/candidates`).flush({ items: [], totalItems: 0, pageNumber: 1, pageSize: 200, totalPages: 0 });
    expect(result).toEqual([]);
  });

  it('bulkTag POSTs ids and tag, remapping ticketId to itemId', () => {
    let result: unknown;
    service.bulkTag(['c1', 'c2'], 'vip').subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/candidates/bulk/tag`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ candidateIds: ['c1', 'c2'], tag: 'vip' });
    req.flush({
      items: [
        { ticketId: 'c1', succeeded: true },
        { ticketId: 'c2', succeeded: false, error: 'nope' },
      ],
    });
    expect(result).toEqual([
      { itemId: 'c1', succeeded: true, error: undefined },
      { itemId: 'c2', succeeded: false, error: 'nope' },
    ]);
  });

  it('importCsv uploads multipart with field "file" and unwraps items', () => {
    const file = new File(['a,b'], 'c.csv', { type: 'text/csv' });
    let result: unknown;
    service.importCsv(file).subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/candidates/import`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body instanceof FormData).toBe(true);
    expect((req.request.body as FormData).get('file')).toBeInstanceOf(File);
    req.flush({ items: [{ rowNumber: 1, succeeded: true }] });
    expect(result).toEqual([{ rowNumber: 1, succeeded: true }]);
  });

  it('refer POSTs the payload', () => {
    service.refer({ firstName: 'A' } as never).subscribe();
    const req = http.expectOne(`${base}/candidates/refer`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ firstName: 'A' });
    req.flush({});
  });
});
