import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { AssignmentService } from './assignment.service';

describe('AssignmentService client scope (Chunk 57b)', () => {
  const base = environment.apiBaseUrl;
  let service: AssignmentService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(AssignmentService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('sends clientId on the timeline only when given', () => {
    service.timeline({ from: '2026-10-01', to: '2026-12-01', clientId: 'c1' }).subscribe();
    const req = http.expectOne((r) => r.url === `${base}/assignments/timeline`);
    expect(req.request.params.get('clientId')).toBe('c1');
    req.flush({});

    service.timeline({ from: '2026-10-01', to: '2026-12-01' }).subscribe();
    const plain = http.expectOne((r) => r.url === `${base}/assignments/timeline`);
    expect(plain.request.params.has('clientId')).toBe(false);
    plain.flush({});
  });

  it('sends clientId on the ending-soon queue only when given', () => {
    service.endingSoon(28, 'c1').subscribe();
    const req = http.expectOne((r) => r.url.startsWith(`${base}/assignments/ending-soon`));
    expect(req.request.params.get('clientId')).toBe('c1');
    req.flush({});

    service.endingSoon(28).subscribe();
    const plain = http.expectOne((r) => r.url.startsWith(`${base}/assignments/ending-soon`));
    expect(plain.request.params.has('clientId')).toBe(false);
    plain.flush({});
  });
});
