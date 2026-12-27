import { Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, FormControl, FormRecord, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { catchError, forkJoin, of } from 'rxjs';
import { StageKindConstants } from '../../api/models/stage-kind-constants';
import { JobEventTypeConstants } from '../../api/models/job-event-type-constants';
import { AuthService } from '../../core/auth/auth.service';
import { ThemeService } from '../../core/theme/theme.service';
import { PageHelpComponent } from '../../shared/components/page-help/page-help';
import { ButtonComponent } from '../../shared/components/button/button';
import { BrandMarkComponent } from '../../shared/components/brand-mark/brand-mark';
import { FormFieldComponent } from '../../shared/components/form-field/form-field';
import { HintComponent } from '../../shared/components/hint/hint';
import { SelectableCardItem, SelectableCardListComponent } from '../../shared/components/selectable-card-list/selectable-card-list';
import { SkeletonComponent } from '../../shared/components/skeleton/skeleton';
import { ToggleComponent } from '../../shared/components/toggle/toggle';
import { ToastService } from '../../shared/notifications/toast.service';
import { Company } from '../../shared/models/company';
import { Job, JobTemplate } from '../../shared/models/job';
import { PipelineTemplate } from '../../shared/models/pipeline';
import { SetupStatus } from '../../shared/models/setup';
import { StarterOptions } from '../../shared/models/starter';
import { JobService } from '../../shared/services/job.service';
import { PipelineService } from '../../shared/services/pipeline.service';
import { SetupService } from '../../shared/services/setup.service';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { CompanyService } from '../admin/company/company.service';
import { ApplyRow, allApplied, initialApplyRows, runStarterApply } from './starter-apply';
import {
  buildSelection,
  canContinueFromPipelines,
  defaultPolicies,
  effectiveDefaultKey,
  effectiveGroupKeys,
  initialGroupKeys,
  inListOrder,
  medicalTemplates,
  preselectedKeys,
} from './starter-selection';
import { SETUP_STEPS, SetupStepId, firstIncompleteStep, isSetupComplete, stepGroups, stepsDone, timeLeftLabel } from './setup-steps';

const HEX_COLOR = /^#[0-9a-fA-F]{6}$/;

// Predefined color palette for quick selection
const PRESET_COLORS = [
  { name: 'Blue', value: '#1e3a8a' },
  { name: 'Purple', value: '#6d28d9' },
  { name: 'Red', value: '#dc2626' },
  { name: 'Green', value: '#15803d' },
  { name: 'Teal', value: '#0d9488' },
  { name: 'Orange', value: '#ea580c' },
  { name: 'Pink', value: '#db2777' },
  { name: 'Indigo', value: '#4f46e5' },
];

/** A job the wizard can post: not already on the career site, not confidential (confidential jobs never show there) and not
 * kept up to date by an integration client (its posting belongs to the client). */
export function isPostable(job: Job): boolean {
  return !job.isPosted && !job.isConfidential && !job.integrationClientId;
}

/** Admin, Recruiter and Manager exist in every workspace and cannot be changed, so the Roles step lists them locked. */
const BUILT_IN_ROLES: SelectableCardItem[] = [
  { key: 'built-in-admin', title: 'Admin', description: 'Full access to everything, including settings and users.', badge: 'Built in', locked: true },
  { key: 'built-in-recruiter', title: 'Recruiter', description: 'Works candidates, jobs and the board day to day.', badge: 'Built in', locked: true },
  { key: 'built-in-manager', title: 'Manager', description: 'Reviews candidates and moves them for the jobs they own.', badge: 'Built in', locked: true },
];

/** The footer's main button: what it says and whether it can be pressed. `null` hides it (nothing to continue with yet). */
export interface SetupPrimaryAction {
  label: string;
  disabled: boolean;
}

/**
 * The first-run setup wizard (NEW-FEATURES-PLAN.md Chunk 48, extended by the starter wizard): company and policies, roles,
 * hiring pipelines and included defaults are ticked on their own steps, "Review and apply" creates them all (nine server calls in
 * order, see starter-apply.ts), then the first job, post and team steps follow.
 * There is no progress state here to lose: the backend computes each step's done flag from existing data (GET /setup/status),
 * and the wizard opens on the first step that is not done. Skipping a step just moves on; nothing records the skip.
 * The ticked choices are only remembered for this visit; nothing is created until "Set up my workspace".
 *
 * Layout: the route sits outside the app shell, so the main left menu is hidden while setting up. The page brings its own step menu
 * (grouped Workspace / Go live, with a progress bar), the current step in the middle, and a fixed footer with Back, "Skip this
 * step" and one main button whose label and action depend on the step (see `primary` / `continueStep`). "Skip setup, I'll finish
 * later" and finishing the last step go to /board, where the normal menu is back.
 */
@Component({
  selector: 'app-setup',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    RouterLink,
    BrandMarkComponent,
    ButtonComponent,
    FormFieldComponent,
    HintComponent,
    PageHelpComponent,
    SelectableCardListComponent,
    SkeletonComponent,
    ToggleComponent,
  ],
  templateUrl: './setup.html',
  styleUrl: './setup.scss',
})
export class SetupComponent {
  private readonly fb = inject(FormBuilder);
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);
  readonly theme = inject(ThemeService);
  private readonly toast = inject(ToastService);
  private readonly setupService = inject(SetupService);
  private readonly companyService = inject(CompanyService);
  private readonly pipelineService = inject(PipelineService);
  private readonly jobService = inject(JobService);

  readonly steps = SETUP_STEPS;
  readonly origin = location.origin;

  readonly loading = signal(true);
  readonly loadError = signal(false);
  readonly status = signal<SetupStatus | null>(null);
  readonly stepIndex = signal(0);
  readonly currentStep = computed(() => this.steps[this.stepIndex()]);
  readonly doneCount = computed(() => {
    const status = this.status();
    return status ? stepsDone(status) : 0;
  });
  readonly allDone = computed(() => {
    const status = this.status();
    return status ? isSetupComplete(status) : false;
  });

  // The step menu and progress bar
  readonly groups = stepGroups();
  readonly timeLeft = computed(() => timeLeftLabel(this.doneCount()));
  /** Width of the progress bar; never 0 so the bar is visible from the first step. */
  readonly progressPercent = computed(() => Math.max(Math.round((this.doneCount() / this.steps.length) * 100), 3));
  readonly stepLabel = computed(() => `Step ${this.stepIndex() + 1} of ${this.steps.length} \u00b7 ${this.currentStep().group}`);
  /** Key of the current step's entry in SETUP_HELP (matches the step ids, e.g. 'setup-company'). */
  readonly currentStepHelpKey = computed(() => `setup-${this.currentStep().id}`);
  readonly isLastStep = computed(() => this.stepIndex() === this.steps.length - 1);
  /** True while a save or the apply run is in flight: moving away then would leave the screen out of step with the server. */
  readonly busy = computed(() => this.savingCompany() || this.applying() || this.posting());

  private company: Company | null = null;
  readonly requirePayRange = signal(false);
  readonly presetColors = PRESET_COLORS;

  // Step 1: company
  readonly companyForm = this.fb.nonNullable.group({
    name: ['', Validators.required],
    website: [''],
    address: [''],
    logoUrl: [''],
    primaryColorHex: ['', Validators.pattern(HEX_COLOR)],
    headline: [''],
    careerSiteDescription: [''],
  });
  readonly savingCompany = signal(false);
  /** One switch per policy the server offers (keyed by the setting's name); applied on the review step, not by "Save". */
  readonly policyForm = new FormRecord<FormControl<boolean>>({});

  // The starter catalogue (policies, extra roles, default-content groups); null when it could not be loaded.
  readonly options = signal<StarterOptions | null>(null);

  // Step 2: roles
  readonly pickedRoleKeys = signal<string[]>([]);
  readonly roleItems = computed<SelectableCardItem[]>(() => [
    ...BUILT_IN_ROLES,
    ...(this.options()?.roles ?? []).map((r) => ({
      key: r.key,
      title: r.name,
      description: r.description,
      detail: r.permissions.map((label) => ({ label })),
    })),
  ]);

  // Step 3: hiring pipelines
  readonly pipelineTemplates = signal<PipelineTemplate[]>([]);
  readonly medicalPipelines = computed(() => medicalTemplates(this.pipelineTemplates()));
  private readonly medicalKeys = computed(() => this.medicalPipelines().map((t) => t.key));
  readonly pickedPipelineKeys = signal<string[]>([]);
  private readonly chosenDefaultKey = signal<string | null>(null);
  /** The default pipeline: the radio choice while it is still ticked, else the first ticked pipeline. */
  readonly defaultPipelineKey = computed(() => effectiveDefaultKey(this.medicalKeys(), this.pickedPipelineKeys(), this.chosenDefaultKey()));
  readonly canContinueFromPipelines = computed(() =>
    canContinueFromPipelines(this.medicalKeys(), this.pickedPipelineKeys(), this.chosenDefaultKey()),
  );
  readonly pipelineItems = computed<SelectableCardItem[]>(() =>
    this.medicalPipelines().map((t) => ({
      key: t.key,
      title: t.name,
      description: t.description,
      detail: t.stages.map((s) => ({ label: s.name, emphasis: s.kind !== StageKindConstants.Active })),
    })),
  );
  /** The radio list offers only the ticked pipelines. */
  readonly defaultItems = computed<SelectableCardItem[]>(() =>
    this.pipelineItems()
      .filter((i) => this.pickedPipelineKeys().includes(i.key))
      .map(({ key, title }) => ({ key, title })),
  );
  readonly chosenPipelineKey = signal<string | null>(null);

  // Step 4: included defaults
  readonly pickedGroupKeys = signal<string[]>([]);
  readonly groupItems = computed<SelectableCardItem[]>(() =>
    (this.options()?.groups ?? []).map((g) => ({
      key: g.key,
      title: g.name,
      description: g.description,
      locked: g.required,
      badge: g.required ? 'Required' : undefined,
    })),
  );

  // Step 5: review and apply
  readonly applyRows = signal<ApplyRow[]>(initialApplyRows());
  readonly applying = signal(false);
  readonly applied = computed(() => allApplied(this.applyRows()));
  readonly applyError = computed(() => this.applyRows().find((r) => r.state === 'failed')?.message ?? null);
  private readonly appliedPipelineKeys = signal<string[]>([]);
  readonly selection = computed(() => {
    const options = this.options();
    return buildSelection({
      policies: this.policyValues(),
      roleKeys: inListOrder(
        (options?.roles ?? []).map((r) => r.key),
        this.pickedRoleKeys(),
      ),
      pipelineKeys: inListOrder(this.medicalKeys(), this.pickedPipelineKeys()),
      defaultPipelineKey: this.defaultPipelineKey(),
      groupKeys: effectiveGroupKeys(options?.groups ?? [], this.pickedGroupKeys()),
    });
  });
  readonly summary = computed(() => {
    const options = this.options();
    const selection = this.selection();
    const names = <T extends { key: string; name: string }>(all: readonly T[], keys: readonly string[]) =>
      all.filter((x) => keys.includes(x.key)).map((x) => x.name);
    return {
      policiesOn: (options?.policies ?? []).filter((p) => this.policyValues()[p.key]).map((p) => p.label),
      roles: names(options?.roles ?? [], selection?.roleKeys ?? []),
      pipelines: names(this.medicalPipelines(), selection?.pipelineKeys ?? []),
      defaultPipeline: this.medicalPipelines().find((t) => t.key === selection?.defaultPipelineKey)?.name ?? null,
      groups: names(options?.groups ?? [], selection?.groupKeys ?? []),
    };
  });
  /** Bumped on every policy change so `policyValues()` (a plain read of the form) stays reactive. */
  private readonly policyVersion = signal(0);

  // Step 6: first job
  readonly jobTemplates = signal<JobTemplate[]>([]);
  readonly sampleIndustryKey = signal<string | null>(null);
  /** The industries offered for a first job: the pipelines just applied, or every template if none were. */
  readonly industryTemplates = computed(() => {
    const applied = this.appliedPipelineKeys();
    const all = this.pipelineTemplates();
    return applied.length > 0 ? all.filter((t) => applied.includes(t.key)) : all;
  });
  readonly activeIndustryKey = computed(
    () => this.sampleIndustryKey() ?? this.chosenPipelineKey() ?? this.industryTemplates()[0]?.key ?? null,
  );
  readonly sampleJobs = computed(() => this.jobTemplates().filter((t) => t.pipelineTemplateKey === this.activeIndustryKey()));

  // Step 7: post
  readonly jobs = signal<Job[]>([]);
  readonly jobsLoading = signal(false);
  readonly postable = computed(() => this.jobs().filter(isPostable));
  readonly selectedJobId = signal<string | null>(null);
  readonly selectedJob = computed(() => this.postable().find((j) => j.id === this.selectedJobId()) ?? null);
  readonly posting = signal(false);
  readonly postError = signal<string | null>(null);
  readonly justPosted = signal(false);

  readonly careerSiteUrl = computed(() => {
    const fromServer = this.status()?.careerSiteUrl;
    if (fromServer) {
      return fromServer;
    }
    const slug = this.auth.currentUser()?.tenantSlug;
    return slug ? `${this.origin}/careers/${encodeURIComponent(slug)}` : null;
  });

  // Step 8: team
  readonly embedSnippet = computed(() => {
    const slug = this.auth.currentUser()?.tenantSlug ?? '';
    return (
      `<div data-hirehub-jobs="${slug}" data-limit="5" data-theme="auto"></div>\n` +
      `<script async src="${this.origin}/embed/hirehub-jobs.js"></script>`
    );
  });

  constructor() {
    forkJoin({
      status: this.setupService.status(),
      company: this.companyService.get().pipe(catchError(() => of(null))),
      pipelineTemplates: this.pipelineService.templates().pipe(catchError(() => of<PipelineTemplate[]>([]))),
      jobTemplates: this.jobService.templates().pipe(catchError(() => of<JobTemplate[]>([]))),
      options: this.setupService.starterOptions().pipe(catchError(() => of<StarterOptions | null>(null))),
    }).subscribe({
      next: ({ status, company, pipelineTemplates, jobTemplates, options }) => {
        this.status.set(status);
        this.pipelineTemplates.set(pipelineTemplates);
        this.jobTemplates.set(jobTemplates);
        this.applyOptions(options);
        this.applyCompany(company);
        this.loading.set(false);
        this.enterStep(firstIncompleteStep(status));
      },
      error: () => {
        this.loadError.set(true);
        this.loading.set(false);
      },
    });
  }

  // --- navigation ---

  goTo(index: number): void {
    if (this.busy()) {
      return;
    }
    if (index >= 0 && index < this.steps.length) {
      this.enterStep(index);
    }
  }

  next(): void {
    this.goTo(this.stepIndex() + 1);
  }

  back(): void {
    this.goTo(this.stepIndex() - 1);
  }

  isDone(index: number): boolean {
    const status = this.status();
    return status ? this.steps[index].done(status) : false;
  }

  /** Same as isDone, addressed by step id so the template does not depend on the step order. */
  isStepDone(id: SetupStepId): boolean {
    return this.isDone(this.indexOf(id));
  }

  goToStep(id: SetupStepId): void {
    this.goTo(this.indexOf(id));
  }

  /** The footer's main button for the current step, or null when the step has nothing to continue with yet (Skip still works). */
  readonly primary = computed<SetupPrimaryAction | null>(() => {
    switch (this.currentStep().id) {
      case 'company':
        return { label: this.savingCompany() ? 'Saving\u2026' : 'Continue', disabled: this.savingCompany() };
      case 'pipelines':
        return { label: 'Continue', disabled: !this.canContinueFromPipelines() };
      case 'review':
        if (this.applied()) {
          return { label: 'Continue', disabled: false };
        }
        return {
          label: this.applying() ? 'Setting up\u2026' : this.applyError() ? 'Try again' : 'Set up my workspace',
          disabled: this.applying() || !this.selection(),
        };
      case 'job':
        return this.isStepDone('job') ? { label: 'Continue', disabled: false } : null;
      case 'post':
        if (this.justPosted() || this.status()?.firstJobPosted) {
          return { label: 'Continue', disabled: false };
        }
        return this.postable().length > 0
          ? { label: this.posting() ? 'Posting\u2026' : 'Post to career site', disabled: this.posting() || !this.selectedJob() }
          : null;
      case 'team':
        return { label: this.allDone() ? 'Finish' : 'Finish for now', disabled: false };
      default:
        return { label: 'Continue', disabled: false };
    }
  });

  /** The footer's main button: does what the current step is for (save, apply, post, finish) and moves on where that applies. */
  continueStep(): void {
    const primary = this.primary();
    if (!primary || primary.disabled) {
      return;
    }
    switch (this.currentStep().id) {
      case 'company':
        this.saveCompany();
        break;
      case 'review':
        if (this.applied()) {
          this.next();
        } else {
          this.applyStarter();
        }
        break;
      case 'post':
        if (this.justPosted() || this.status()?.firstJobPosted) {
          this.next();
        } else {
          this.postSelectedJob();
        }
        break;
      case 'team':
        this.finish();
        break;
      default:
        this.next();
    }
  }

  private indexOf(id: SetupStepId): number {
    return this.steps.findIndex((s) => s.id === id);
  }

  finish(): void {
    void this.router.navigate(['/board']);
  }

  private enterStep(index: number): void {
    this.stepIndex.set(index);
    this.postError.set(null);
    if (this.steps[index].id === 'post') {
      this.loadJobs();
    }
  }

  private refreshStatus(): void {
    this.setupService.status().subscribe({ next: (status) => this.status.set(status), error: () => undefined });
  }

  // --- step 1: company ---

  private applyCompany(company: Company | null): void {
    this.company = company;
    this.requirePayRange.set(company?.requireCompensationRangeForPosting === true);
    if (company) {
      this.companyForm.patchValue({
        name: company.name,
        website: company.website ?? '',
        address: company.address ?? '',
        logoUrl: company.logoUrl ?? '',
        primaryColorHex: company.primaryColorHex ?? '',
        headline: company.headline ?? '',
        careerSiteDescription: company.careerSiteDescription ?? '',
      });
    }
  }

  saveCompany(): void {
    if (this.savingCompany()) {
      return;
    }
    if (this.companyForm.invalid || !this.company) {
      this.companyForm.markAllAsTouched();
      if (!this.company) {
        this.toast.error("Couldn't load your company profile, so it can't be saved here. Use Admin > Company instead.");
      }
      return;
    }

    const raw = this.companyForm.getRawValue();
    // PUT /company replaces every field: send back everything that was loaded, changing only the seven this step edits.
    // (The policy switches are not sent here: the server applies them on the review step from the company it reads itself.)
    const payload: Company = {
      ...this.company,
      name: raw.name.trim(),
      website: raw.website.trim(),
      address: raw.address.trim(),
      logoUrl: raw.logoUrl.trim() || null,
      primaryColorHex: raw.primaryColorHex.trim() || null,
      headline: raw.headline.trim() || null,
      careerSiteDescription: raw.careerSiteDescription.trim() || null,
    };

    this.savingCompany.set(true);
    this.companyService.update(payload).subscribe({
      next: (saved) => {
        this.savingCompany.set(false);
        this.applyCompany(saved ?? payload);
        this.toast.success('Company profile saved.');
        this.refreshStatus();
        this.next();
      },
      error: (err: unknown) => {
        this.savingCompany.set(false);
        this.toast.error(extractServerErrorMessage(err, "Couldn't save your company profile. Please try again."));
      },
    });
  }

  private policyValues(): Record<string, boolean> {
    this.policyVersion();
    return this.policyForm.getRawValue();
  }

  /** Builds the switches and the starting ticks from the server's catalogue (its defaults, never our own). */
  private applyOptions(options: StarterOptions | null): void {
    this.options.set(options);
    this.pickedPipelineKeys.set(preselectedKeys(this.medicalPipelines()));
    if (!options) {
      return;
    }
    for (const [key, on] of Object.entries(defaultPolicies(options.policies))) {
      this.policyForm.addControl(key, new FormControl(on, { nonNullable: true }));
    }
    this.policyForm.valueChanges.subscribe(() => this.policyVersion.update((v) => v + 1));
    this.pickedRoleKeys.set(options.roles.filter((r) => r.defaultChecked).map((r) => r.key));
    this.pickedGroupKeys.set(initialGroupKeys(options.groups));
  }

  // --- step 3: hiring pipelines ---

  pickDefaultPipeline(keys: readonly string[]): void {
    this.chosenDefaultKey.set(keys[0] ?? null);
  }

  // --- step 5: review and apply ---

  /** "Set up my workspace": runs the nine server steps in order. On an error it stops and shows the message; pressing it
   * again resumes at the step that failed, because the finished steps are not repeated and each server step skips items that
   * already exist. */
  applyStarter(): void {
    const selection = this.selection();
    if (this.applying() || !selection) {
      return;
    }
    this.applying.set(true);
    runStarterApply((step) => this.setupService.applyStarterStep(step, selection), this.applyRows).subscribe((ok) => {
      this.applying.set(false);
      this.refreshStatus();
      if (ok) {
        this.appliedPipelineKeys.set(selection.pipelineKeys);
        this.chosenPipelineKey.set(selection.defaultPipelineKey);
        this.sampleIndustryKey.set(null);
        this.toast.success('Your workspace is set up.');
      }
    });
  }

  // --- step 6: first job ---

  pickIndustry(key: string): void {
    this.sampleIndustryKey.set(key);
  }

  /** Opens the existing job form, pre-filled from a sample (or blank); it returns here after saving. */
  startJob(templateKey?: string): void {
    void this.router.navigate(['/jobs/new'], {
      queryParams: templateKey ? { template: templateKey, from: 'setup' } : { from: 'setup' },
    });
  }

  // --- step 7: post ---

  private loadJobs(): void {
    this.jobsLoading.set(true);
    this.jobService
      .list()
      .pipe(catchError(() => of<Job[]>([])))
      .subscribe((jobs) => {
        this.jobs.set(jobs);
        this.jobsLoading.set(false);
        const candidates = jobs.filter(isPostable);
        if (!candidates.some((j) => j.id === this.selectedJobId())) {
          // The list has no defined order; the wizard just made the job, so offer the last one first.
          this.selectedJobId.set(candidates.length > 0 ? candidates[candidates.length - 1].id : null);
        }
      });
  }

  selectJob(id: string): void {
    this.selectedJobId.set(id);
    this.postError.set(null);
  }

  postSelectedJob(): void {
    const job = this.selectedJob();
    if (!job || this.posting()) {
      return;
    }

    this.posting.set(true);
    this.postError.set(null);
    // A job is on the career site once it is both open and posted.
    const open$ = job.isOpen ? of(job) : this.jobService.recordEvent(job.id, JobEventTypeConstants.Opened);
    open$.subscribe({
      next: () => {
        this.jobService.recordEvent(job.id, JobEventTypeConstants.Posted).subscribe({
          next: () => this.afterPosted(),
          error: (err: unknown) => this.onPostFailed(err),
        });
      },
      error: (err: unknown) => this.onPostFailed(err),
    });
  }

  private afterPosted(): void {
    this.posting.set(false);
    this.justPosted.set(true);
    this.toast.success('Job posted to your career site.');
    this.refreshStatus();
    this.loadJobs();
  }

  private onPostFailed(err: unknown): void {
    this.posting.set(false);
    this.postError.set(
      extractServerErrorMessage(
        err,
        this.requirePayRange()
          ? "Couldn't post the job. Your settings require a pay range before posting, so edit the job and add one."
          : "Couldn't post the job. Please try again.",
      ),
    );
  }

  async copy(text: string, what: string): Promise<void> {
    try {
      if (!navigator.clipboard) {
        throw new Error('Clipboard unavailable');
      }
      await navigator.clipboard.writeText(text);
      this.toast.success(`${what} copied`);
    } catch {
      this.toast.error(`Could not copy the ${what.toLowerCase()} -- select it and copy it manually.`);
    }
  }

  // --- Brand color selection ---

  selectPresetColor(colorValue: string): void {
    this.companyForm.patchValue({ primaryColorHex: colorValue });
  }

  isValidColor(value: string | null): boolean {
    if (!value || value === '') return true; // Empty is allowed (optional field)
    return HEX_COLOR.test(value);
  }
}
