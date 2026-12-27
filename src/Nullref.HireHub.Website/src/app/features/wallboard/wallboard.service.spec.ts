import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { WallboardService } from './wallboard.service';

describe('WallboardService', () => {
  let http: HttpTestingController;
  let service: WallboardService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    service = TestBed.inject(WallboardService);
  });

  afterEach(() => http.verify());

  it('gets /wallboard with the time zone', () => {
    service.get('America/Chicago').subscribe();
    const req = http.expectOne((r) => r.url === `${environment.apiBaseUrl}/wallboard`);
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('timeZone')).toBe('America/Chicago');
    req.flush({});
  });

  it('sends no time zone parameter when there is none', () => {
    service.get(null).subscribe();
    const req = http.expectOne((r) => r.url === `${environment.apiBaseUrl}/wallboard`);
    expect(req.request.params.has('timeZone')).toBe(false);
    req.flush({});
  });

  it('reads the kiosk wallboard from the public route with the token in a header, not the URL', () => {
    service.getKiosk('acme', 'tok-123', 'America/Chicago').subscribe();
    const req = http.expectOne((r) => r.url === `${environment.apiBaseUrl}/public/acme/wallboard`);
    expect(req.request.method).toBe('GET');
    expect(req.request.headers.get('X-Kiosk-Token')).toBe('tok-123');
    expect(req.request.urlWithParams).not.toContain('tok-123');
    expect(req.request.params.get('timeZone')).toBe('America/Chicago');
    req.flush({});
  });

  it('manages the kiosk link: status, create (POST), revoke (DELETE)', () => {
    service.kioskStatus().subscribe();
    http.expectOne({ method: 'GET', url: `${environment.apiBaseUrl}/wallboard/kiosk-token` }).flush({ isActive: false });

    service.createKioskToken().subscribe();
    http.expectOne({ method: 'POST', url: `${environment.apiBaseUrl}/wallboard/kiosk-token` }).flush({ token: 't', createdAt: '2026-10-11T00:00:00Z' });

    service.revokeKioskToken().subscribe();
    http.expectOne({ method: 'DELETE', url: `${environment.apiBaseUrl}/wallboard/kiosk-token` }).flush(null);
  });
});
