import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { CardComponent } from '../../../shared/components/card/card';
import { ButtonComponent } from '../../../shared/components/button/button';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { FileDropzoneComponent } from '../../../shared/components/file-dropzone/file-dropzone';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { CareersService, PublicCompanyModel, PublicJobDetailModel } from '../careers.service';
import { formatCompensationRange } from '../../../shared/utils/compensation';
import { PublicApplicationService } from '../../../api/services/public-application.service';
import { JobQuestionModel } from '../../../api/models/job-question-model';
import { CustomFieldTypeConstants } from '../../../api/models/custom-field-type-constants';
import { ApplicationFunnelEventTypeConstants } from '../../../api/models/application-funnel-event-type-constants';
import { SubmitApplicationModel } from '../../../api/models/submit-application-model';
import { ReferralLinkService } from '../referral-link';

@Component({
  selector: 'app-apply',
  standalone: true,
  imports: [
    RouterLink,
    FormsModule,
    CardComponent,
    ButtonComponent,
    FileDropzoneComponent,
    FormFieldComponent,
    SkeletonComponent,
  ],
  templateUrl: './apply.html',
  styleUrl: './apply.scss',
})
export class ApplyComponent {
  // Exposed so the template can compare q.type against the real string enum members
  // directly, matching analytics.ts's ReportTypeConstants exposure pattern.
  readonly CustomFieldTypeConstants = CustomFieldTypeConstants;

  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly careersService = inject(CareersService);
  private readonly applicationService = inject(PublicApplicationService);

  readonly tenantSlug = this.route.snapshot.paramMap.get('tenantSlug')!;
  readonly jobId = this.route.snapshot.paramMap.get('jobId')!;

  /** Chunk 49c: `?src=flyer` (from a printed flyer's QR code, carried through job-detail's Apply link) is sent as
   *  SubmitApplicationModel.source so the application is reported as "Flyer / QR". Any other value is ignored. */
  private readonly source = this.route.snapshot.queryParamMap.get('src') === 'flyer' ? 'flyer' : null;

  /** Phase 3: the referral code of the link the visitor came through (`?ref=` here or remembered from the board or the job page), or null. */
  private readonly referralCode = inject(ReferralLinkService).resolve(this.tenantSlug, this.route.snapshot.queryParamMap.get('ref'));

  // Telemetry session ID created once per form lifecycle
  readonly sessionId = typeof crypto !== 'undefined' && crypto.randomUUID
    ? crypto.randomUUID()
    : 'session-' + Math.random().toString(36).substring(2, 15);

  readonly job = signal<PublicJobDetailModel | null>(null);
  readonly company = signal<PublicCompanyModel | null>(null);
  readonly questions = signal<JobQuestionModel[]>([]);
  readonly loading = signal(true);
  readonly notFound = signal(false);

  // Form State
  readonly firstName = signal('');
  readonly lastName = signal('');
  readonly email = signal('');
  readonly phone = signal('');
  /** Client-side mirror of the server's 10MB resume limit (the hint on the dropzone says the same). */
  readonly resumeMaxBytes = 10 * 1024 * 1024;
  /** File shown in the resume dropzone (null = empty zone). */
  readonly resumeFile = signal<File | null>(null);
  readonly resumeFileName = signal<string | null>(null);
  readonly resumeStorageKey = signal<string | null>(null);
  readonly resumeUploading = signal(false);
  readonly resumeUploadError = signal<string | null>(null);
  readonly autofillDetected = signal(false);
  /** Chunk 22: SubmitApplicationModel.optOutOfIntegrityChecks -- a candidate-facing opt-out of
   * the soft heuristic flagging only (Ticket.IntegrityFlagged/IntegrityFlagReason). Never
   * affects the hard blocklist or the hard duplicate-application rule, and setting it true does
   * not change this form's timing, response, or feedback in any visible way (see apply.html). */
  readonly optOutOfIntegrityChecks = signal(false);

  // Answers keyed by customFieldId
  readonly answers = signal<Record<string, string>>({});
  private readonly viewedQuestionIds = new Set<string>();

  // Overall page state: 'form' | 'submitting' | 'confirmed' | 'already-applied' | 'error'
  readonly step = signal<'form' | 'submitting' | 'confirmed' | 'already-applied' | 'error'>('form');
  readonly errorMessage = signal<string | null>(null);

  constructor() {
    this.careersService.getCompany(this.tenantSlug).subscribe({
      next: (comp) => this.company.set(comp),
      // eslint-disable-next-line @typescript-eslint/no-empty-function -- branding is optional, missing company data is non-fatal
      error: () => {},
    });

    this.careersService.getJob(this.tenantSlug, this.jobId).subscribe({
      next: (j) => {
        this.job.set(j);
        this.loading.set(false);
        // An external job is applied for on its source site: no form is shown, so nothing was "started" here.
        if (!j.externalUrl) {
          this.trackFunnelEvent(ApplicationFunnelEventTypeConstants.Started);
        }
      },
      error: () => {
        this.notFound.set(true);
        this.loading.set(false);
      },
    });

    this.applicationService.apiV1PublicTenantSlugJobsJobIdQuestionsGet({
      tenantSlug: this.tenantSlug,
      jobId: this.jobId,
    }).subscribe({
      next: (qList) => {
        const sorted = [...qList.items].sort((a, b) => a.displayOrder - b.displayOrder);
        this.questions.set(sorted);
      },
      // eslint-disable-next-line @typescript-eslint/no-empty-function -- no screener questions is a valid empty state
      error: () => {},
    });
  }

  /**
   * The dropzone already enforced the accepted types and the 10MB limit. `null` means the user
   * removed the file, so the uploaded resume (and what was autofilled from it) is forgotten.
   */
  onResumeFileSelected(file: File | null): void {
    this.resumeFile.set(file);
    this.resumeUploadError.set(null);
    if (!file) {
      this.resumeFileName.set(null);
      this.resumeStorageKey.set(null);
      this.autofillDetected.set(false);
      return;
    }

    this.resumeUploading.set(true);
    this.resumeUploadError.set(null);

    this.applicationService.apiV1PublicTenantSlugJobsJobIdResumePost$FormData({
      tenantSlug: this.tenantSlug,
      jobId: this.jobId,
      body: { file },
    }).subscribe({
      next: (res) => {
        this.resumeUploading.set(false);
        this.resumeFileName.set(res.resumeFileName || file.name);
        this.resumeStorageKey.set(res.resumeStorageKey || null);

        // Autofill parsed fields if present
        if (res.parsedFields) {
          let autofilled = false;
          if (res.parsedFields.firstName && !this.firstName()) {
            this.firstName.set(res.parsedFields.firstName);
            autofilled = true;
          }
          if (res.parsedFields.lastName && !this.lastName()) {
            this.lastName.set(res.parsedFields.lastName);
            autofilled = true;
          }
          if (res.parsedFields.email && !this.email()) {
            this.email.set(res.parsedFields.email);
            autofilled = true;
          }
          if (res.parsedFields.phone && !this.phone()) {
            this.phone.set(res.parsedFields.phone);
            autofilled = true;
          }
          this.autofillDetected.set(autofilled);
        }
      },
      error: (err) => {
        this.resumeUploading.set(false);
        // Empty the dropzone again so the applicant can pick a (different) file.
        this.resumeFile.set(null);
        this.resumeUploadError.set(
          err.error?.message || 'Failed to upload resume. Please choose a valid PDF, Word or Text document under 10MB.'
        );
      },
    });
  }

  onQuestionFocus(customFieldId: string): void {
    if (!this.viewedQuestionIds.has(customFieldId)) {
      this.viewedQuestionIds.add(customFieldId);
      this.trackFunnelEvent(ApplicationFunnelEventTypeConstants.QuestionViewed, customFieldId);
    }
  }

  onQuestionChange(customFieldId: string, value: string): void {
    const current = { ...this.answers() };
    current[customFieldId] = value;
    this.answers.set(current);

    if (value && value.trim().length > 0) {
      this.trackFunnelEvent(ApplicationFunnelEventTypeConstants.QuestionAnswered, customFieldId);
    }
  }

  formatCompensation(): string | null {
    const job = this.job();
    return job ? formatCompensationRange(job) : null;
  }

  onSubmit(): void {
    if (this.step() === 'submitting') {
      return;
    }
    this.errorMessage.set(null);

    // Validate required contact fields
    if (!this.firstName().trim() || !this.lastName().trim()) {
      this.errorMessage.set('First name and last name are required.');
      return;
    }
    if (!this.email().trim()) {
      this.errorMessage.set('Email address is required.');
      return;
    }

    // Validate required questions
    for (const q of this.questions()) {
      if (q.isRequired) {
        const answer = this.answers()[q.customFieldId];
        if (!answer || !answer.trim()) {
          this.errorMessage.set(`Please answer the required question: "${q.name}"`);
          return;
        }
      }
    }

    this.step.set('submitting');

    const model: SubmitApplicationModel = {
      firstName: this.firstName().trim(),
      lastName: this.lastName().trim(),
      email: this.email().trim(),
      phone: this.phone().trim() || null,
      resumeFileName: this.resumeFileName(),
      resumeStorageKey: this.resumeStorageKey(),
      answers: this.answers(),
      optOutOfIntegrityChecks: this.optOutOfIntegrityChecks(),
      source: this.source,
      referralCode: this.referralCode,
    };

    this.applicationService.apiV1PublicTenantSlugJobsJobIdApplyPost({
      tenantSlug: this.tenantSlug,
      jobId: this.jobId,
      body: model,
    }).subscribe({
      next: () => {
        this.trackFunnelEvent(ApplicationFunnelEventTypeConstants.Submitted);
        this.step.set('confirmed');
      },
      error: (err) => {
        if (err.status === 409) {
          this.step.set('already-applied');
        } else if (err.status === 404) {
          this.errorMessage.set('This position is no longer accepting applications.');
          this.step.set('error');
        } else {
          this.errorMessage.set(err.error?.message || 'Submission failed. Please check your information and try again.');
          this.step.set('form');
        }
      },
    });
  }

  private trackFunnelEvent(eventType: ApplicationFunnelEventTypeConstants, customFieldId?: string): void {
    this.applicationService.apiV1PublicTenantSlugJobsJobIdFunnelEventsPost({
      tenantSlug: this.tenantSlug,
      jobId: this.jobId,
      body: [
        {
          sessionId: this.sessionId,
          eventType,
          customFieldId: customFieldId || null,
        },
      ],
    }).subscribe({
      // eslint-disable-next-line @typescript-eslint/no-empty-function -- telemetry failure must never block the user
      error: () => {},
    });
  }
}
