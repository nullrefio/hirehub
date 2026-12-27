import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { StaffLandingPageConstants } from '../../../api/models/staff-landing-page-constants';
import { PublicDemoService } from '../../../api/services/public-demo.service';
import { AuthService } from '../../../core/auth/auth.service';
import { CurrentUser } from '../../../core/auth/auth.models';
import { LoginComponent } from './login';

describe('LoginComponent', () => {
  const login = vi.fn<(r: unknown) => Observable<CurrentUser>>();
  const staffAccounts = vi.fn<() => Observable<void>>();

  function create() {
    TestBed.configureTestingModule({
      imports: [LoginComponent],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { login } },
        { provide: PublicDemoService, useValue: { apiV1PublicDemoStatusGet: staffAccounts } },
      ],
    });
    const fixture = TestBed.createComponent(LoginComponent);
    fixture.detectChanges();
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);
    return { c: fixture.componentInstance, navigate, fixture };
  }

  beforeEach(() => {
    login.mockReset();
    staffAccounts.mockReset();
    staffAccounts.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 404 })));
  });

  it('starts blank and invalid: nothing is pre-filled', () => {
    const { c } = create();
    expect(c.form.getRawValue()).toEqual({ email: '', password: '' });
    expect(c.form.valid).toBe(false);
    expect(c.submitting()).toBe(false);
    expect(c.errorMessage()).toBeNull();
  });

  it('is a plain sign-in form: no demo logins card, no shared password, no candidate section', () => {
    const { fixture } = create();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('form')).not.toBeNull();
    expect(el.querySelector('[data-testid="candidate-section"]')).toBeNull();
    expect(el.textContent).not.toContain('Demo logins');
    expect(el.textContent?.toLowerCase()).not.toContain('password for every');
    expect(el.querySelector('code')).toBeNull();
  });

  it('rejects a malformed email', () => {
    const { c } = create();
    c.form.setValue({ email: 'nope', password: 'x' });
    expect(c.form.controls.email.hasError('email')).toBe(true);
    expect(c.form.invalid).toBe(true);
  });

  it('does not call the API and marks fields touched when invalid', () => {
    const { c } = create();
    c.form.setValue({ email: '', password: '' });
    c.submit();
    expect(login).not.toHaveBeenCalled();
    expect(c.form.controls.email.touched).toBe(true);
    expect(c.form.controls.password.touched).toBe(true);
  });

  it('logs in and navigates to My Desk on success', () => {
    login.mockReturnValue(of({} as CurrentUser));
    const { c, navigate } = create();
    c.form.setValue({ email: 'a@b.io', password: 'pw' });
    c.submit();
    expect(login).toHaveBeenCalledWith({ email: 'a@b.io', password: 'pw' });
    expect(navigate).toHaveBeenCalledWith(['/desk']);
    expect(c.submitting()).toBe(false);
    expect(c.errorMessage()).toBeNull();
  });

  it('navigates to the board when the user chose it as their start page', () => {
    login.mockReturnValue(of({ landingPage: StaffLandingPageConstants.Board } as CurrentUser));
    const { c, navigate } = create();
    c.form.setValue({ email: 'a@b.io', password: 'pw' });
    c.submit();
    expect(navigate).toHaveBeenCalledWith(['/board']);
  });

  it.each([
    [401, 'Invalid email or password.'],
    [400, 'Invalid email or password.'],
    [0, 'Could not reach the server. Check your connection and try again.'],
    [500, 'Something went wrong signing you in. Please try again.'],
  ])('maps HTTP %s to a friendly message', (code, message) => {
    login.mockReturnValue(throwError(() => new HttpErrorResponse({ status: code })));
    const { c, navigate } = create();
    c.form.setValue({ email: 'a@b.io', password: 'pw' });
    c.submit();
    expect(c.errorMessage()).toBe(message);
    expect(c.submitting()).toBe(false);
    expect(navigate).not.toHaveBeenCalled();
  });

  it('clears a previous error when submitting again', () => {
    login.mockReturnValueOnce(throwError(() => new HttpErrorResponse({ status: 401 })));
    login.mockReturnValueOnce(of({} as CurrentUser));
    const { c } = create();
    c.form.setValue({ email: 'a@b.io', password: 'pw' });
    c.submit();
    expect(c.errorMessage()).not.toBeNull();
    c.submit();
    expect(c.errorMessage()).toBeNull();
  });

  describe('live demo link', () => {
    it('is hidden when the staff-accounts call 404s (demo off)', () => {
      const { c, fixture } = create();
      expect(c.demoAvailable()).toBe(false);
      expect(fixture.nativeElement.querySelector('[data-testid="demo-link"]')).toBeNull();
      expect(fixture.nativeElement.querySelector('a[href="/demo"]')).toBeNull();
    });

    it('shows "Try the live demo" linking to /demo when the call succeeds', () => {
      staffAccounts.mockReturnValue(of(undefined));
      const { c, fixture } = create();
      expect(c.demoAvailable()).toBe(true);
      const link = fixture.nativeElement.querySelector('[data-testid="demo-link"] a') as HTMLAnchorElement;
      expect(link.getAttribute('href')).toBe('/demo');
      expect(link.textContent).toContain('Try the live demo');
      expect(fixture.nativeElement.textContent).toContain('Just looking?');
    });
  });
});
