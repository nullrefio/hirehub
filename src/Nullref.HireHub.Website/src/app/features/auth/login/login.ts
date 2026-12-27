import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { PublicDemoService } from '../../../api/services/public-demo.service';
import { landingRoute } from '../../../core/auth/landing';
import { AuthService } from '../../../core/auth/auth.service';
import { BrandMarkComponent } from '../../../shared/components/brand-mark/brand-mark';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, BrandMarkComponent, ButtonComponent, CardComponent, FormFieldComponent],
  templateUrl: './login.html',
  styleUrl: './login.scss',
})
export class LoginComponent {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly demo = inject(PublicDemoService);

  readonly form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
  });

  readonly submitting = signal(false);
  readonly errorMessage = signal<string | null>(null);

  /**
   * True only when GET public/demo/status succeeds (the server's DemoSite:StaffLoginsEnabled flag is
   * on), which is the only time the "Try the live demo" link is shown. The endpoint is a config read
   * with no database access, so the link appears almost immediately. A 404 or any other error leaves
   * it false, so a production sign-in page has no demo link at all.
   */
  readonly demoAvailable = signal(false);

  constructor() {
    this.demo.apiV1PublicDemoStatusGet().subscribe({
      next: () => this.demoAvailable.set(true),
      error: () => this.demoAvailable.set(false),
    });
  }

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

    this.auth.login(this.form.getRawValue()).subscribe({
      next: (user) => {
        this.submitting.set(false);
        this.router.navigate([landingRoute(user)]);
      },
      error: (err: HttpErrorResponse) => {
        this.submitting.set(false);
        this.errorMessage.set(this.messageFor(err));
      },
    });
  }

  private messageFor(err: HttpErrorResponse): string {
    if (err.status === 401 || err.status === 400) {
      return 'Invalid email or password.';
    }
    if (err.status === 0) {
      return 'Could not reach the server. Check your connection and try again.';
    }
    return 'Something went wrong signing you in. Please try again.';
  }
}
