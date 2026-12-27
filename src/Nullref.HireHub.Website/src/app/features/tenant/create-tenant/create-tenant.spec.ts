import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { CurrentUser } from '../../../core/auth/auth.models';
import { ToastService } from '../../../shared/notifications/toast.service';
import { CreateTenantComponent } from './create-tenant';
import { CreateTenantResponse, TenantService } from './tenant.service';

const valid = {
  companyName: 'Acme',
  adminFirstName: 'Ada',
  adminLastName: 'Lovelace',
  adminEmail: 'ada@acme.io',
  adminPassword: 'password123',
};

describe('CreateTenantComponent', () => {
  const createTenant = vi.fn<(r: unknown) => Observable<CreateTenantResponse>>();
  const login = vi.fn<(r: unknown) => Observable<CurrentUser>>();
  const info = vi.fn();

  function create() {
    TestBed.configureTestingModule({
      imports: [CreateTenantComponent],
      providers: [
        provideRouter([]),
        { provide: TenantService, useValue: { createTenant } },
        { provide: AuthService, useValue: { login } },
        { provide: ToastService, useValue: { info } },
      ],
    });
    const fixture = TestBed.createComponent(CreateTenantComponent);
    fixture.detectChanges();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    return { c: fixture.componentInstance, navigate };
  }

  beforeEach(() => {
    createTenant.mockReset();
    login.mockReset();
    info.mockReset();
  });

  describe('validation', () => {
    it('is invalid when empty', () => {
      expect(create().c.form.invalid).toBe(true);
    });

    it('requires a password of at least 10 characters with a letter and a number', () => {
      const { c } = create();
      c.form.setValue({ ...valid, adminPassword: 'short1' });
      expect(c.form.controls.adminPassword.hasError('minlength')).toBe(true);
      c.form.setValue({ ...valid, adminPassword: 'onlyletterslong' });
      expect(c.form.controls.adminPassword.hasError('letterAndDigit')).toBe(true);
      c.form.setValue({ ...valid, adminPassword: '1234567890123' });
      expect(c.form.controls.adminPassword.hasError('letterAndDigit')).toBe(true);
      c.form.setValue(valid);
      expect(c.form.valid).toBe(true);
    });

    it('requires a valid admin email', () => {
      const { c } = create();
      c.form.setValue({ ...valid, adminEmail: 'bad' });
      expect(c.form.controls.adminEmail.hasError('email')).toBe(true);
    });

    it('does not call the API when invalid', () => {
      const { c } = create();
      c.submit();
      expect(createTenant).not.toHaveBeenCalled();
      expect(c.form.controls.companyName.touched).toBe(true);
    });
  });

  describe('submit', () => {
    it('creates the tenant, logs the admin in and navigates to the setup wizard', () => {
      createTenant.mockReturnValue(of({ tenantId: 't1' }));
      login.mockReturnValue(of({} as CurrentUser));
      const { c, navigate } = create();
      c.form.setValue(valid);
      c.submit();
      expect(createTenant).toHaveBeenCalledWith({
        tenantName: 'Acme',
        companyName: 'Acme',
        adminFirstName: 'Ada',
        adminLastName: 'Lovelace',
        adminEmail: 'ada@acme.io',
        adminPassword: 'password123',
      });
      expect(login).toHaveBeenCalledWith({ email: 'ada@acme.io', password: 'password123' });
      expect(c.success()).toBe(true);
      expect(c.submitting()).toBe(false);
      expect(navigate).toHaveBeenCalledWith(['/setup']);
    });

    it('falls back to the login page with a toast when auto-login fails', () => {
      createTenant.mockReturnValue(of({ tenantId: 't1' }));
      login.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
      const { c, navigate } = create();
      c.form.setValue(valid);
      c.submit();
      expect(info).toHaveBeenCalledWith('Tenant created — please sign in.');
      expect(navigate).toHaveBeenCalledWith(['/login']);
      expect(c.submitting()).toBe(false);
      expect(c.errorMessage()).toBeNull();
    });

    it.each([
      [new HttpErrorResponse({ status: 409 }), 'A tenant with that company name or admin email already exists.'],
      [new HttpErrorResponse({ status: 400, error: { message: 'Bad company' } }), 'Bad company'],
      [new HttpErrorResponse({ status: 400, error: {} }), 'Could not create tenant. Please try again.'],
      [new HttpErrorResponse({ status: 0 }), 'Could not reach the server. Check your connection and try again.'],
      [new HttpErrorResponse({ status: 500 }), 'Could not create tenant. Please try again.'],
    ])('maps creation failure %#', (err, message) => {
      createTenant.mockReturnValue(throwError(() => err));
      const { c, navigate } = create();
      c.form.setValue(valid);
      c.submit();
      expect(c.errorMessage()).toBe(message);
      expect(c.submitting()).toBe(false);
      expect(c.success()).toBe(false);
      expect(login).not.toHaveBeenCalled();
      expect(navigate).not.toHaveBeenCalled();
    });
  });
});
