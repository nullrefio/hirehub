import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { CsvExportService } from './csv-export.service';

describe('CsvExportService', () => {
  const base = environment.apiBaseUrl;
  let service: CsvExportService;
  let http: HttpTestingController;
  let savedNames: string[];

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(CsvExportService);
    http = TestBed.inject(HttpTestingController);
    savedNames = [];
    (URL as unknown as { createObjectURL: () => string }).createObjectURL = () => 'blob:test';
    (URL as unknown as { revokeObjectURL: () => void }).revokeObjectURL = () => undefined;
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
      savedNames.push(this.download);
    });
  });

  afterEach(() => {
    http.verify();
    vi.restoreAllMocks();
  });

  it('asks for a blob with the non-empty params and saves it under the name the API gives', () => {
    let name = '';
    service.download('/analytics/export', { Report: 'funnel', JobId: '', From: '2026-10-01' }, 'funnel').subscribe((n) => (name = n));
    const req = http.expectOne((r) => r.url === `${base}/analytics/export`);
    expect(req.request.method).toBe('GET');
    expect(req.request.responseType).toBe('blob');
    expect(req.request.params.get('Report')).toBe('funnel');
    expect(req.request.params.has('JobId')).toBe(false);
    req.flush(new Blob(['a,b']), { headers: { 'Content-Disposition': 'attachment; filename="funnel-2026-10-09.csv"' } });
    expect(name).toBe('funnel-2026-10-09.csv');
    expect(savedNames).toEqual(['funnel-2026-10-09.csv']);
  });

  it('uses a dated fallback name when the response names none', () => {
    let name = '';
    service.download('/candidates/export', {}, 'candidates').subscribe((n) => (name = n));
    http.expectOne(`${base}/candidates/export`).flush(new Blob(['x']));
    expect(name).toMatch(/^candidates-\d{4}-\d{2}-\d{2}\.csv$/);
  });

  it('hands a failure back with its JSON body readable', async () => {
    const failure = new Promise<{ status: number; error: { message: string } }>((resolve) => {
      service.download('/submittals/export', {}, 'submittals').subscribe({ error: (e) => resolve(e) });
    });
    http.expectOne(`${base}/submittals/export`).flush(new Blob([JSON.stringify({ message: 'Too many rows.' })]), { status: 422, statusText: 'Unprocessable' });
    const err = await failure;
    expect(err.status).toBe(422);
    expect(err.error.message).toBe('Too many rows.');
    expect(savedNames).toEqual([]);
  });
});
