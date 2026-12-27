import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { BrandMarkComponent } from '../../../shared/components/brand-mark/brand-mark';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { ToastService } from '../../../shared/notifications/toast.service';
import { PASSWORD_HINT, passwordPolicyValidators } from '../../../shared/validators/password-policy';
import { TenantService } from './tenant.service';

@Component({
  selector: 'app-create-tenant',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, BrandMarkComponent, ButtonComponent, CardComponent, FormFieldComponent],
  templateUrl: './create-tenant.html',
  styleUrl: './create-tenant.scss',
})
export class CreateTenantComponent {
  private readonly fb = inject(FormBuilder);
  private readonly tenantService = inject(TenantService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly toastService = inject(ToastService);

  readonly passwordHint = PASSWORD_HINT;

  readonly form = this.fb.nonNullable.group({
    companyName: ['', Validators.required],
    adminFirstName: ['', Validators.required],
    adminLastName: ['', Validators.required],
    adminEmail: ['', [Validators.required, Validators.email]],
    adminPassword: ['', passwordPolicyValidators],
  });

  readonly submitting = signal(false);
  readonly errorMessage = signal<string | null>(null);
  readonly success = signal(false);

  submit(): void {
    if (this.submitting()) {
      return;
    }
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.submitting.set(true);
    this.errorMessage.set(null);

    const { adminEmail, adminPassword } = this.form.getRawValue();

    const { companyName, adminFirstName, adminLastName } = this.form.getRawValue();

    // The workspace (tenant) name is the company name; the server needs both fields.
    this.tenantService
      .createTenant({
        tenantName: companyName.trim(),
        companyName: companyName.trim(),
        adminFirstName: adminFirstName.trim(),
        adminLastName: adminLastName.trim(),
        adminEmail,
        adminPassword,
      })
      .subscribe({
      next: () => {
        this.success.set(true);
        // Provisioning succeeded; log the new admin straight in rather than
        // making them re-type the password they just entered.
        this.auth.login({ email: adminEmail, password: adminPassword }).subscribe({
          next: () => {
            this.submitting.set(false);
            // A brand-new workspace lands in the setup wizard, not on an empty board.
            this.router.navigate(['/setup']);
          },
          error: () => {
            // Tenant exists but the auto-login call failed (e.g. API hiccup) —
            // fall back to sending them to sign in manually.
            this.submitting.set(false);
            this.toastService.info('Tenant created — please sign in.');
            this.router.navigate(['/login']);
          },
        });
      },
      error: (err: HttpErrorResponse) => {
        this.submitting.set(false);
        this.errorMessage.set(this.messageFor(err));
      },
    });
  }

  private messageFor(err: HttpErrorResponse): string {
    if (err.status === 409) {
      return 'A tenant with that company name or admin email already exists.';
    }
    if (err.status === 400 && typeof err.error?.message === 'string') {
      return err.error.message;
    }
    if (err.status === 0) {
      return 'Could not reach the server. Check your connection and try again.';
    }
    return 'Could not create tenant. Please try again.';
  }
}
