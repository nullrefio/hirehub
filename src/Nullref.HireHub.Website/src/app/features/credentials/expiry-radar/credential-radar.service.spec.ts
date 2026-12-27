import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { CredentialRadarService } from './credential-radar.service';

describe('CredentialRadarService', () => {
  let service: CredentialRadarService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(CredentialRadarService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('gets the radar for the look-ahead, with the recruiter only when given', () => {
    service.getExpiring(60).subscribe();
    const plain = http.expectOne((r) => r.url === '/api/v1/credentials/expiring');
    expect(plain.request.method).toBe('GET');
    expect(plain.request.params.get('days')).toBe('60');
    expect(plain.request.params.has('recruiterUserId')).toBe(false);
    plain.flush({});

    service.getExpiring(90, 'u-1').subscribe();
    const mine = http.expectOne((r) => r.url === '/api/v1/credentials/expiring');
    expect(mine.request.params.get('recruiterUserId')).toBe('u-1');
    mine.flush({});
  });

  it('posts the renewal reminder for one credential', () => {
    let result: unknown;
    service.sendRenewalReminder('c-1').subscribe((r) => (result = r));

    const req = http.expectOne('/api/v1/credentials/c-1/renewal-reminder');
    expect(req.request.method).toBe('POST');
    req.flush({ credentialId: 'c-1', lastReminderAt: '2026-10-05T12:00:00Z', emailSent: true });

    expect(result).toEqual({ credentialId: 'c-1', lastReminderAt: '2026-10-05T12:00:00Z', emailSent: true });
  });
});
