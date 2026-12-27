import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { PublicCandidateAuthService } from '../../../api/services/public-candidate-auth.service';
import { CandidateSessionService } from '../../../core/candidate/candidate-session.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { CareersService, PublicCompanyModel } from '../../careers/careers.service';

/**
 * Candidate hub entry: enter your email, get a sign-in link. The confirmation is identical
 * whether or not the email has an application (and on any API failure but a rate limit), so
 * this page can never be used to find out who applied.
 */
@Component({
  selector: 'app-candidate-sign-in',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, ButtonComponent, CardComponent, FormFieldComponent],
  templateUrl: './sign-in.html',
  styleUrl: './sign-in.scss',
})
export class CandidateSignInComponent {
  private readonly fb = inject(FormBuilder);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly auth = inject(PublicCandidateAuthService);
  private readonly session = inject(CandidateSessionService);
  private readonly careers = inject(CareersService);

  readonly tenantSlug = this.route.snapshot.paramMap.get('tenantSlug')!;

  readonly form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
  });

  readonly submitting = signal(false);
  readonly sent = signal(false);
  readonly errorMessage = signal<string | null>(null);
  /** Career-site branding; purely cosmetic, so a failed lookup just leaves it out. */
  readonly company = signal<PublicCompanyModel | null>(null);

  constructor() {
    if (this.session.isSignedIn(this.tenantSlug)) {
      void this.router.navigate(['/careers', this.tenantSlug, 'my', 'applications'], {
        replaceUrl: true,
      });
      return;
    }
    this.careers.getCompany(this.tenantSlug).subscribe({
      next: (company) => this.company.set(company),
      error: () => undefined,
    });
  }

  submit(): void {
    if (this.submitting()) {
      return;
    }
    const control = this.form.controls.email;
    if (control.value !== control.value.trim()) {
      control.setValue(control.value.trim());
    }
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.submitting.set(true);
    this.errorMessage.set(null);
    this.auth
      .apiV1PublicTenantSlugCandidateAuthRequestLinkPost({
        tenantSlug: this.tenantSlug,
        body: { email: this.form.controls.email.value.trim() },
      })
      .subscribe({
        next: () => this.finish(),
        error: (err: unknown) => {
          if (err instanceof HttpErrorResponse && err.status === 429) {
            this.submitting.set(false);
            this.errorMessage.set(
              'Too many requests right now. Please wait a few minutes and try again.',
            );
            return;
          }
          // Any other outcome looks exactly like success (no account enumeration).
          this.finish();
        },
      });
  }

  /** Back to the form, e.g. to correct a typo in the email. */
  reset(): void {
    this.sent.set(false);
  }

  private finish(): void {
    this.submitting.set(false);
    this.sent.set(true);
  }
}
