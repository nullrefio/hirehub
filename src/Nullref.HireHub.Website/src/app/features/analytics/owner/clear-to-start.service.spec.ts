import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ApiConfiguration } from '../../../api/api-configuration';
import { clearToStartReport } from './owner-fixtures';
import { ClearToStartService } from './clear-to-start.service';

describe('ClearToStartService (Chunk 64b)', () => {
  let http: HttpTestingController;
  let service: ClearToStartService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), { provide: ApiConfiguration, useValue: { rootUrl: 'http://api.test' } }] });
    http = TestBed.inject(HttpTestingController);
    service = TestBed.inject(ClearToStartService);
  });

  afterEach(() => http.verify());

  it('asks for the server default window and returns the body', () => {
    let result: unknown;
    service.get().subscribe((r) => (result = r));
    const req = http.expectOne('http://api.test/api/v1/assignments/clear-to-start');
    expect(req.request.method).toBe('GET');
    req.flush(clearToStartReport());
    expect((result as { days: number }).days).toBe(14);
  });

  it('passes a look-ahead as days', () => {
    service.get(7).subscribe();
    http.expectOne('http://api.test/api/v1/assignments/clear-to-start?days=7').flush(clearToStartReport({ days: 7 }));
  });
});
