import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { AuthService } from '../auth/auth.service';
import { CandidateSessionService } from '../candidate/candidate-session.service';
import { authInterceptor } from './auth.interceptor';
import { candidateAuthInterceptor } from './candidate-auth.interceptor';

describe('candidateAuthInterceptor', () => {
  const base = environment.apiBaseUrl;
  let http: HttpClient;
  let controller: HttpTestingController;
  let session: CandidateSessionService;
  let navigate: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor, candidateAuthInterceptor])),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: { token: () => 'staff-token' } },
      ],
    });
    http = TestBed.inject(HttpClient);
    controller = TestBed.inject(HttpTestingController);
    session = TestBed.inject(CandidateSessionService);
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    session.start({
      accessToken: 'cand-token',
      expiresAtUtc: new Date(Date.now() + 3600_000).toISOString(),
      tenantSlug: 'acme',
    });
  });

  afterEach(() => {
    controller.verify();
    sessionStorage.clear();
  });

  it('attaches the candidate token (and not the staff token) to candidate URLs', () => {
    http.get(`${base}/candidate/me`).subscribe();
    const req = controller.expectOne(`${base}/candidate/me`);
    expect(req.request.headers.get('Authorization')).toBe('Bearer cand-token');
    req.flush({});
  });

  it('does not attach the candidate token to any other URL', () => {
    for (const url of [
      `${base}/tickets`,
      `${base}/candidates/1`,
      `${base}/public/acme/company`,
      `${base}/public/acme/candidate-auth/verify`,
      `${base}/users?next=/candidate/me`,
      '/x',
    ]) {
      http.get(url).subscribe();
      const req = controller.expectOne(url);
      expect(req.request.headers.get('Authorization'), url).not.toBe('Bearer cand-token');
      req.flush({});
    }
  });

  it('does not attach an expired candidate token', () => {
    session.start({
      accessToken: 'old',
      expiresAtUtc: new Date(Date.now() - 1000).toISOString(),
      tenantSlug: 'acme',
    });
    http.get(`${base}/candidate/me`).subscribe({ error: () => undefined });
    const req = controller.expectOne(`${base}/candidate/me`);
    expect(req.request.headers.has('Authorization')).toBe(false);
    req.flush('', { status: 401, statusText: 'Unauthorized' });
  });

  it('on 401 clears the session, routes to that tenant sign-in and rethrows', () => {
    const onError = vi.fn();
    http.get(`${base}/candidate/applications`).subscribe({ error: onError });
    controller
      .expectOne(`${base}/candidate/applications`)
      .flush('', { status: 401, statusText: 'Unauthorized' });

    expect(session.token()).toBeNull();
    expect(session.isSignedIn('acme')).toBe(false);
    expect(navigate).toHaveBeenCalledWith(['/careers', 'acme', 'my']);
    expect(onError).toHaveBeenCalledTimes(1);
    expect(onError.mock.calls[0][0].status).toBe(401);
  });

  it('keeps the session on other errors', () => {
    http.get(`${base}/candidate/me`).subscribe({ error: () => undefined });
    controller.expectOne(`${base}/candidate/me`).flush('', { status: 500, statusText: 'Boom' });
    expect(session.isSignedIn('acme')).toBe(true);
    expect(navigate).not.toHaveBeenCalled();
  });

  it('ignores 401s from non-candidate URLs', () => {
    http.get(`${base}/tickets`).subscribe({ error: () => undefined });
    controller.expectOne(`${base}/tickets`).flush('', { status: 401, statusText: 'Unauthorized' });
    expect(session.isSignedIn('acme')).toBe(true);
    expect(navigate).not.toHaveBeenCalled();
  });
});
