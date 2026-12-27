import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { AuthService } from '../auth/auth.service';
import { authInterceptor } from './auth.interceptor';

describe('authInterceptor', () => {
  const token = signal<string | null>(null);
  let http: HttpClient;
  let controller: HttpTestingController;

  beforeEach(() => {
    token.set(null);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: { token } },
      ],
    });
    http = TestBed.inject(HttpClient);
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => controller.verify());

  it('adds a Bearer Authorization header when a token is present', () => {
    token.set('abc123');
    http.get('/x').subscribe();
    const req = controller.expectOne('/x');
    expect(req.request.headers.get('Authorization')).toBe('Bearer abc123');
    req.flush({});
  });

  it('leaves the request untouched when there is no token', () => {
    http.get('/x').subscribe();
    const req = controller.expectOne('/x');
    expect(req.request.headers.has('Authorization')).toBe(false);
    req.flush({});
  });

  it('never sends the staff token to candidate or public API URLs', () => {
    token.set('staff-token');
    const urls = [
      `${environment.apiBaseUrl}/candidate/me`,
      `${environment.apiBaseUrl}/candidate/applications?x=1`,
      `${environment.apiBaseUrl}/public/acme/candidate-auth/verify`,
      `${environment.apiBaseUrl}/public/acme/company`,
    ];
    for (const url of urls) {
      http.get(url).subscribe();
      const req = controller.expectOne(url);
      expect(req.request.headers.has('Authorization'), url).toBe(false);
      req.flush({});
    }
  });

  it('still sends the staff token to staff URLs that merely mention candidate/public in the query or a longer segment', () => {
    token.set('staff-token');
    const urls = [
      `${environment.apiBaseUrl}/candidates/1`,
      `${environment.apiBaseUrl}/users?next=/candidate/me`,
      `${environment.apiBaseUrl}/publications`,
    ];
    for (const url of urls) {
      http.get(url).subscribe();
      const req = controller.expectOne(url);
      expect(req.request.headers.get('Authorization'), url).toBe('Bearer staff-token');
      req.flush({});
    }
  });
});
