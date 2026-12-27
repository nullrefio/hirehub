import { Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { catchError, of } from 'rxjs';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { ToggleComponent } from '../../../shared/components/toggle/toggle';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { Company } from '../../../shared/models/company';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { ToastService } from '../../../shared/notifications/toast.service';
import { CompanyService } from './company.service';
import { HintComponent } from '../../../shared/components/hint/hint';
import { EmbedJobsPanelComponent } from './embed-panel/embed-jobs-panel';
import { BoardSettingsComponent } from './board-settings/board-settings';
import { KioskPanelComponent } from './kiosk-panel/kiosk-panel';
import { BoardCardColorModeConstants } from '../../../api/models/board-card-color-mode-constants';
import { BoardCardPillConstants } from '../../../api/models/board-card-pill-constants';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

type CompanyToggleKey = Exclude<
  {
    [K in keyof Company]-?: NonNullable<Company[K]> extends boolean ? K : never;
  }[keyof Company],
  undefined
>;

interface CompanyToggle {
  key: CompanyToggleKey;
  label: string;
  hint?: string;
  /** Plain-English help shown in the "?" popover next to the switch (from walk-through A3). */
  help: string;
}

@Component({
  selector: 'app-company',
  standalone: true,
  imports: [PageHelpComponent, ReactiveFormsModule, ButtonComponent, CardComponent, FormFieldComponent, ToggleComponent, ModalComponent, SkeletonComponent, HintComponent, EmbedJobsPanelComponent, BoardSettingsComponent, KioskPanelComponent],
  templateUrl: './company.html',
  styleUrl: './company.scss',
})
export class CompanyComponent {
  private readonly fb = inject(FormBuilder);
  private readonly companyService = inject(CompanyService);
  private readonly toastService = inject(ToastService);

  readonly loading = signal(true);
  readonly saved = signal(false);
  readonly loadError = signal(false);
  readonly saving = signal(false);
  readonly showForm = signal(false);

  /** Last saved/loaded company; the read-only summary renders from this, the form edits a copy. */
  private readonly company = signal<Company | null>(null);

  readonly toggles: readonly CompanyToggle[] = [
    {
      key: 'guaranteedOutcomeNotificationEnabled',
      label: 'Surface ghosted candidates',
      help: "Fills the Ghosted list with candidates who were rejected or withdrew more than 3 days ago and haven't been emailed since. Most agencies turn this on.",
    },
    {
      key: 'showOutcomeReasonToCandidates',
      label: 'Show rejection reason to candidates',
      help: "Shows the outcome reason on the candidate's status page. Leave it off unless your reasons are worded for candidates to read.",
    },
    {
      key: 'automationsEnabled',
      label: 'Enable automation rules',
      help: 'Master switch for Admin › Automations. While it is off, no automation rule runs.',
    },
    {
      key: 'identityVerificationEnabled',
      label: 'Enable candidate identity verification',
      help: 'Reserved for a future identity-check provider. It has no effect today, so leave it off.',
    },
    {
      key: 'requireCompensationRangeForPosting',
      label: 'Require a compensation range before a job can be posted',
      hint: 'Recommended if you operate in a pay-transparency jurisdiction. HireHub does not determine this for you -- this is your own judgment call about your disclosure obligations.',
      help: 'Blocks publishing a job that has no pay range. Consider turning it on if pay-transparency laws apply where you hire (for example Colorado, New York or California).',
    },
    {
      key: 'requireOpeningsForHires',
      label: 'Require an approved opening before a candidate can be hired',
      help: 'Headcount control: nobody can be hired without an approved opening. Meant for in-house HR teams; most agencies leave it off.',
    },
    {
      key: 'requireOpeningsForJobs',
      label: 'Require an approved opening before a job can be created',
      help: "Headcount control: a job can't be created without an approved opening. Most agencies leave it off.",
    },
    {
      key: 'retentionPurgeEnabled',
      label: 'Enable scheduled purging of tickets past their retention window',
      help: 'Actually deletes application records once the retention period in Admin › Record Keeping has passed. Turn it on only after you have confirmed that period.',
    },
    {
      key: 'slaAlertingEnabled',
      label: 'Send nightly stalled-candidate digest emails',
      help: 'Sends a nightly email listing candidates who have sat in a stage longer than its target. Optional. Stage targets are set by HireHub support.',
    },
    {
      key: 'feedbackRemindersEnabled',
      label: 'Remind interviewers about overdue interview feedback',
      help: "Emails an interviewer who hasn't submitted their scorecard once the delay below has passed after the interview, and again, with a copy to the job's recruiter, at three times that delay. Never more than two reminders.",
    },
    {
      key: 'blockSubmitWhenCredentialsMissing',
      label: 'Block moving a candidate to a Submitted to client or offer stage while required credentials are missing',
      help: "Off, the board only warns before a candidate with missing, expired or unverified required credentials is moved to a Submitted to client or offer stage. On, that move is refused until the credentials are ready.",
    },
    {
      key: 'blockDuplicateSubmittals',
      label: 'Block sending a candidate to a client who was already sent them',
      help: 'Off, the submit dialog and the ticket drawer only warn "Already submitted to ..." when the candidate (or another record with the same email) was sent to the same client inside the ownership window below. On, that submittal is refused, whether it comes from moving a card or from recording it by hand. A withdrawn submittal never counts.',
    },
    {
      key: 'wallboardShowsNames',
      label: 'Show candidate names on the TV wallboard',
      help: 'Off, the wallboard (opened from My Desk) shows counts, recruiter names and job titles only, which suits a screen that visitors can see. On, its "Starts this week" and "Submittals today" lists also name the candidate (first name and last initial) for staff who can read candidates.',
    },
    {
      key: 'showHcssMeasureIds',
      label: 'Show Joint Commission measure IDs (HCSS-6/7)',
      help: 'For agencies certified by the Joint Commission for Health Care Staffing Services: labels the personnel-file completeness figures on Analytics, Owner with HCSS-6 (per diem) and HCSS-7 (travel). Off, the report uses plain words only.',
    },
  ];

  readonly summary = computed<Company>(
    () => this.company() ?? ({ ...this.form.getRawValue() } as Company),
  );

  /** The summary line for the board auto-hide setting. */
  readonly hideClosedSummary = computed(() => {
    const days = this.summary().boardHideClosedAfterDays;
    if (days === null) {
      return 'Never hidden';
    }
    const n = days ?? 14;
    return `After ${n} ${n === 1 ? 'day' : 'days'}`;
  });

  /** The summary line for the Local radius setting (Chunk 68a). */
  readonly localRadiusSummary = computed(() => {
    const miles = this.summary().localRadiusMiles;
    return miles === null || miles === undefined ? 'Off' : `${miles} ${miles === 1 ? 'mile' : 'miles'}`;
  });

  readonly form = this.fb.nonNullable.group({
    id: [''],
    name: ['', Validators.required],
    website: [''],
    address: [''],
    // Career-site branding (blank means unset). PUT /company replaces every field, so these must round-trip through this
    // form even for someone who never touches them.
    logoUrl: [''],
    primaryColorHex: ['', Validators.pattern(/^#[0-9a-fA-F]{6}$/)],
    headline: [''],
    careerSiteDescription: [''],
    automationsEnabled: [false],
    guaranteedOutcomeNotificationEnabled: [false],
    identityVerificationEnabled: [false],
    requireCompensationRangeForPosting: [false],
    requireOpeningsForHires: [false],
    requireOpeningsForJobs: [false],
    blockSubmitWhenCredentialsMissing: [false],
    blockDuplicateSubmittals: [false],
    wallboardShowsNames: [false],
    showHcssMeasureIds: [false],
    retentionPurgeEnabled: [false],
    showOutcomeReasonToCandidates: [false],
    slaAlertingEnabled: [false],
    feedbackRemindersEnabled: [true],
    feedbackReminderAfterHours: [24, [Validators.required, Validators.min(1), Validators.max(168)]],
    submittalFeedbackHours: [48, [Validators.required, Validators.min(1), Validators.max(720)]],
    submittalOwnershipDays: [90, [Validators.required, Validators.min(1), Validators.max(365)]],
    // Board auto-hide (52c). The wire field is number | null (null = never hide); the form splits it into a number and a
    // "never hide" checkbox so the number box never has to hold an empty value.
    boardHideClosedAfterDays: [14, [Validators.required, Validators.min(1), Validators.max(365)]],
    boardNeverHide: [false],
    // Local radius (68a). The wire field is number | null (null = off); like the board auto-hide it is split into a number and an "Off" checkbox.
    localRadiusMiles: [50, [Validators.required, Validators.min(1), Validators.max(500)]],
    localRadiusOff: [false],
    // Board card colour and pills (52d): edited by app-board-settings, not by this form, but PUT /company replaces every field, so
    // they must round-trip through it or saving the profile would reset them.
    boardCardColorMode: [BoardCardColorModeConstants.StageTime],
    boardCardPills: new FormControl<BoardCardPillConstants[] | null>(null),
  });

  constructor() {
    // Ticking "never hide" disables the day box, which also takes it out of validation.
    this.form.controls.boardNeverHide.valueChanges.subscribe((never) => {
      const days = this.form.controls.boardHideClosedAfterDays;
      if (never) {
        days.disable({ emitEvent: false });
      } else {
        days.enable({ emitEvent: false });
      }
    });
    this.form.controls.localRadiusOff.valueChanges.subscribe((off) => {
      const miles = this.form.controls.localRadiusMiles;
      if (off) {
        miles.disable({ emitEvent: false });
      } else {
        miles.enable({ emitEvent: false });
      }
    });
    this.companyService
      .get()
      .pipe(
        catchError(() => {
          this.loadError.set(true);
          return of(null);
        }),
      )
      .subscribe((company) => {
        this.loading.set(false);
        if (company) {
          this.company.set(company);
          this.form.patchValue(this.formValue(company));
        }
      });
  }

  /** app-board-settings saved the colour mode and pills: adopt the saved company, so the profile form does not send the old values back. */
  onBoardSettingsSaved(company: Company): void {
    this.company.set(company);
    this.form.patchValue({
      boardCardColorMode: company.boardCardColorMode ?? BoardCardColorModeConstants.StageTime,
      boardCardPills: company.boardCardPills ?? null,
    });
  }

  /** The last saved company, for app-board-settings. */
  readonly savedCompany = computed(() => this.company());

  startEdit(): void {
    const current = this.company();
    if (current) {
      this.form.reset({ ...this.form.getRawValue(), ...this.formValue(current) });
    }
    this.saved.set(false);
    this.showForm.set(true);
  }

  cancel(): void {
    this.showForm.set(false);
  }

  save(): void {
    if (this.saving()) {
      return;
    }
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.saved.set(false);
    this.saving.set(true);
    const { boardNeverHide, boardHideClosedAfterDays, localRadiusOff, localRadiusMiles, ...raw } = this.form.getRawValue();
    const payload: Company = {
      ...raw,
      boardHideClosedAfterDays: boardNeverHide ? null : boardHideClosedAfterDays,
      localRadiusMiles: localRadiusOff ? null : Number(localRadiusMiles),
      logoUrl: raw.logoUrl.trim() || null,
      primaryColorHex: raw.primaryColorHex.trim() || null,
      headline: raw.headline.trim() || null,
      careerSiteDescription: raw.careerSiteDescription.trim() || null,
    };
    this.companyService.update(payload).subscribe({
      next: () => {
        this.saving.set(false);
        this.company.set(payload);
        this.showForm.set(false);
        this.saved.set(true);
        this.toastService.success('Company profile saved.');
      },
      error: () => {
        this.saving.set(false);
        this.toastService.error("Couldn't save company profile. Please try again.");
      },
    });
  }

  /** The company as form values: the four branding fields are nullable on the wire but plain strings in the form. */
  private formValue(company: Company) {
    return {
      ...company,
      logoUrl: company.logoUrl ?? '',
      primaryColorHex: company.primaryColorHex ?? '',
      headline: company.headline ?? '',
      careerSiteDescription: company.careerSiteDescription ?? '',
      // An omitted field means the server default (14); an explicit null means never hide.
      boardNeverHide: company.boardHideClosedAfterDays === null,
      boardHideClosedAfterDays: company.boardHideClosedAfterDays ?? 14,
      // An omitted or null radius means off (existing companies read null until an admin sets one).
      localRadiusOff: (company.localRadiusMiles ?? null) === null,
      localRadiusMiles: company.localRadiusMiles ?? 50,
      boardCardColorMode: company.boardCardColorMode ?? BoardCardColorModeConstants.StageTime,
      boardCardPills: company.boardCardPills ?? null,
    };
  }
}
