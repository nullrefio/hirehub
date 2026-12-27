import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { Candidate } from '../../../shared/models/candidate';
import { CandidateService } from '../../../shared/services/candidate.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { HintComponent } from '../../../shared/components/hint/hint';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/**
 * "Refer a candidate" (TIER0-CHUNK14-SPEC.md §0 Decisions 7-9, Chunk 14 Part B) — reachable by
 * ANY authenticated user, not just recruiting staff. This is the entire point of an employee
 * referral program: an engineer or salesperson with zero recruiting permissions is exactly who
 * refers candidates in practice. app.routes.ts's `refer` route is gated by authGuard ONLY, no
 * roleGuard/permissions data, matching POST /candidates/refer's own
 * [Authorize] + [HasPermissionSkipValidate] server-side gate (confirmed directly by reading
 * CandidateController.Refer) — the first route/nav-link pair in this app with that shape.
 *
 * A referral creates a ticket-less Candidate in the talent pool (Decision 9) — there is no
 * pipeline/ticket for the referring employee to follow afterward, so the success state below
 * says so plainly ("we'll take it from here") instead of implying next steps they could track.
 */
@Component({
  selector: 'app-refer-candidate',
  standalone: true,
  imports: [PageHelpComponent, HintComponent, ReactiveFormsModule, ButtonComponent, CardComponent, FormFieldComponent],
  templateUrl: './refer-candidate.html',
  styleUrl: './refer-candidate.scss',
})
export class ReferCandidateComponent {
  private readonly fb = inject(FormBuilder);
  private readonly candidateService = inject(CandidateService);

  readonly form = this.fb.nonNullable.group({
    firstName: ['', Validators.required],
    lastName: ['', Validators.required],
    email: [''],
    phone: [''],
    note: [''],
  });

  readonly submitting = signal(false);
  readonly errorMessage = signal<string | null>(null);
  readonly referred = signal<Candidate | null>(null);

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    if (this.submitting()) {
      return;
    }
    const raw = this.form.getRawValue();
    this.submitting.set(true);
    this.errorMessage.set(null);

    this.candidateService
      .refer({
        firstName: raw.firstName,
        lastName: raw.lastName,
        email: raw.email || undefined,
        phone: raw.phone || undefined,
        note: raw.note || undefined,
      })
      .subscribe({
        next: (candidate) => {
          this.submitting.set(false);
          this.referred.set(candidate);
        },
        error: (err: HttpErrorResponse) => {
          this.submitting.set(false);
          this.errorMessage.set(
            extractServerErrorMessage(err, "Couldn't submit this referral. Please try again."),
          );
        },
      });
  }

  referAnother(): void {
    this.referred.set(null);
    this.form.reset({ firstName: '', lastName: '', email: '', phone: '', note: '' });
  }
}
