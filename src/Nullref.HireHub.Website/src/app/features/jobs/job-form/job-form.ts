import { Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { catchError, map, of, switchMap } from 'rxjs';
import { ButtonComponent } from '../../../shared/components/button/button';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { ToggleComponent } from '../../../shared/components/toggle/toggle';
import { ToastService } from '../../../shared/notifications/toast.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { PalettePickerComponent } from '../../../shared/components/palette-picker/palette-picker';
import { isPaletteKey } from '../../../shared/utils/board-palette';
import { CreateJobPayload, JobTemplate, UpdateJobPayload } from '../../../shared/models/job';
import { JobService } from '../../../shared/services/job.service';
import { Pipeline } from '../../../shared/models/pipeline';
import { PipelineService } from '../../../shared/services/pipeline.service';
import { CompensationPeriodConstants } from '../../../api/models/compensation-period-constants';
import { CredentialTypeModel } from '../../../api/models/credential-type-model';
import { JobCredentialRequirementService } from '../job-credential-requirement.service';
import { FacilityPickerComponent } from '../../../shared/components/facility-picker/facility-picker';
import {
  CredentialRequirementPickerComponent,
  RequirementChoices,
  applyRequirementChoice,
  requirementChoices,
  requirementInputs,
} from '../../../shared/components/credential-requirement-picker/credential-requirement-picker';
import { FacilityModel } from '../../../api/models/facility-model';
import { ClientCredentialRequirementModel } from '../../../api/models/client-credential-requirement-model';
import { ClientService } from '../../../shared/services/client.service';
import { HintComponent } from '../../../shared/components/hint/hint';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/**
 * Combined create/edit form for a job, shown as a popup dialog over the job list (Website/AGENTS.md's Chunk 23 design note -- "a
 * min/max amount pair, a currency text field ... and a CompensationPeriodConstants dropdown"
 * -- plus the plain create/edit affordance this codebase never had at all before now,
 * identified as a scope gap by the lead session's own PROGRESS.md entry ("Piece 1
 * (compensation fields on 'the job-edit form') -- blocked, spec/codebase contradiction") and
 * resolved by building this). Routed as a child of the job list (rendered in its <router-outlet>)
 * at /jobs/new (create) and /jobs/:id/edit (edit) -- mode is decided purely from whether the route has an `id` param,
 * never a separate flag.
 *
 * Pipeline and confidential are create-only: JobController.Create's CreateJobModel carries
 * both, but JobController.Update's UpdateJobModel has neither field at all (confirmed
 * directly against the real C# source, not assumed). Both are immutable server-side once a
 * job exists, so this form never shows them in edit mode, and never attempts to fake an
 * update to them.
 *
 * First-run setup wizard (Chunk 48): `?template=<key>` (create mode) pre-fills the title and description from that sample job
 * (GET /jobs/templates) and carries the sample's summary and employment type along, which CreateJobModel accepts on create
 * only. `?from=setup` sends the person back to /setup after saving or closing, instead of to the job's scorecard or the list.
 * An unknown or unloadable template key just leaves the form blank.
 *
 * Compensation (min/max/currency/period) is editable in both modes. CreateJobModel.Validate()
 * and UpdateJobModel.Validate() both reject a partially-filled compensation range (all four
 * fields together, or all four null) and Min > Max -- mirrored client-side in
 * validateCompensation() below so a recruiter gets an inline message rather than a raw 400.
 */
@Component({
  selector: 'app-job-form',
  standalone: true,
  imports: [PageHelpComponent, HintComponent, ReactiveFormsModule, ButtonComponent, ModalComponent, FormFieldComponent, ToggleComponent, SkeletonComponent, PalettePickerComponent, FacilityPickerComponent, CredentialRequirementPickerComponent],
  templateUrl: './job-form.html',
  styleUrl: './job-form.scss',
})
export class JobFormComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder);
  private readonly jobService = inject(JobService);
  private readonly clientService = inject(ClientService);
  private readonly pipelineService = inject(PipelineService);
  private readonly toastService = inject(ToastService);
  private readonly requirementService = inject(JobCredentialRequirementService);

  readonly CompensationPeriod = CompensationPeriodConstants;

  readonly jobId = this.route.snapshot.paramMap.get('id');
  readonly isEditMode = this.jobId !== null;
  private readonly templateKey = this.route.snapshot.queryParamMap.get('template');
  private readonly fromSetup = this.route.snapshot.queryParamMap.get('from') === 'setup';
  /** Summary and employment type of the sample job the form was pre-filled from (the form has no fields for them). */
  private templateExtras: { summary: string | null; employmentType: string | null } = { summary: null, employmentType: null };
  readonly heading = computed(() => (this.isEditMode ? 'Edit job' : 'New job'));

  readonly pipelines = signal<Pipeline[]>([]);

  /** Chunk 57a: the facility record the job is at (picked from the clients' facilities), and the facility text an older job carries without one.
   * Not form controls: the picker owns its own box and reports the whole record. */
  readonly facilityId = signal<string | null>(null);
  readonly facilityName = signal<string | null>(null);
  private originalFacilityId: string | null = null;

  /** The credential types a job can ask for, and what this job asks of each: 'required' (a candidate needs it to be done),
   * 'optional' (listed as nice to have, not counted) or absent (not asked). Saved with PUT jobs/{id}/credential-requirements
   * right after the job itself; an unloadable catalog just hides the section. */
  readonly credentialTypes = signal<CredentialTypeModel[]>([]);
  /** Chunk 57c: what the job's facility and its client ask for on top of this list. Shown for information: readiness adds them to the job's own automatically, so nothing here is copied or saved with the job. */
  readonly clientRequirements = signal<ClientCredentialRequirementModel[]>([]);
  readonly clientRequirementsFrom = signal<string | null>(null);
  readonly clientRequirementsText = computed(() => this.clientRequirements().map((r) => (r.isRequired ? r.typeName : `${r.typeName} (nice to have)`)).join(', '));
  readonly requirements = signal<RequirementChoices>({});

  readonly loading = signal(this.isEditMode);
  readonly loadError = signal(false);
  readonly saving = signal(false);
  readonly compensationError = signal<string | null>(null);
  /** Name of the integration client that owns this job (Chunk 46c), or null for a job staff manage. A managed job is
   * read-only here: the server refuses edits with 409 job_managed_by_integration. */
  readonly managedBy = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    title: ['', Validators.required],
    pipelineId: [''],
    isConfidential: [false],
    description: [''],
    location: [''],
    /** A board palette key, '' for no colour (Chunk 52d: the card colour bar in Specialty mode). */
    color: [''],
    compensationMin: [null as number | null],
    compensationMax: [null as number | null],
    compensationCurrency: [''],
    compensationPeriod: [''],
  });

  constructor() {
    this.requirementService
      .types()
      .pipe(catchError(() => of<CredentialTypeModel[]>([])))
      .subscribe((types) => this.credentialTypes.set(types));
    if (this.isEditMode) {
      this.requirementService
        .list(this.jobId!)
        .pipe(catchError(() => of([])))
        .subscribe((items) => {
          this.requirements.set(requirementChoices(items));
        });
    }
    if (!this.isEditMode) {
      this.pipelineService
        .list()
        .pipe(catchError(() => of<Pipeline[]>([])))
        .subscribe((pipelines) => this.pipelines.set(pipelines));
      if (this.templateKey) {
        this.applyTemplate(this.templateKey);
      }
      return;
    }

    this.jobService
      .get(this.jobId!)
      .pipe(
        catchError(() => {
          this.loadError.set(true);
          return of(null);
        }),
      )
      .subscribe((job) => {
        this.loading.set(false);
        if (job) {
          if (job.integrationClientId) {
            this.managedBy.set(job.integrationClientName ?? 'an integration client');
          }
          this.facilityId.set(job.facilityId ?? null);
          this.originalFacilityId = job.facilityId ?? null;
          this.facilityName.set(job.facility ?? null);
          this.loadClientRequirements(job.facilityId ?? null, null);
          this.form.patchValue({
            title: job.title,
            description: job.description ?? '',
            location: job.location ?? '',
            color: isPaletteKey(job.color) ? job.color : '',
            compensationMin: job.compensationMin ?? null,
            compensationMax: job.compensationMax ?? null,
            compensationCurrency: job.compensationCurrency ?? '',
            compensationPeriod: job.compensationPeriod ?? '',
          });
          if (this.managedBy()) {
            this.form.disable();
          }
        }
      });
  }

  onFacilityPicked(facility: FacilityModel | null): void {
    this.facilityId.set(facility?.id ?? null);
    this.facilityName.set(facility?.name ?? null);
    this.loadClientRequirements(facility?.id ?? null, facility);
    this.form.markAsDirty();
  }

  /** Reads what the facility's client asks for (its client-wide rows and this facility's own). `known` is the facility record when the picker just reported it; otherwise it is looked up. A failure just hides the note. */
  private loadClientRequirements(facilityId: string | null, known: FacilityModel | null): void {
    this.clientRequirements.set([]);
    this.clientRequirementsFrom.set(null);
    if (!facilityId) return;
    const facility$ = known ? of(known) : this.clientService.allFacilities(true).pipe(map((all) => all.find((f) => f.id === facilityId) ?? null));
    facility$
      .pipe(
        switchMap((facility) =>
          facility
            ? this.clientService.credentialRequirements(facility.clientId).pipe(map((rows) => ({ facility, rows })))
            : of(null),
        ),
        catchError(() => of(null)),
      )
      .subscribe((result) => {
        // A slow answer for a facility the person has already moved away from is ignored.
        if (!result || this.facilityId() !== facilityId) return;
        this.clientRequirements.set(result.rows.filter((r) => !r.facilityId || r.facilityId === facilityId));
        this.clientRequirementsFrom.set(result.facility.clientName ?? null);
      });
  }

  setRequirement(typeId: string, value: string): void {
    this.requirements.set(applyRequirementChoice(this.requirements(), typeId, value));
  }

  /** Saves the picked credential types after the job is saved. A failure keeps the job (it is already saved) and tells the person. */
  private saveRequirements(jobId: string, done: () => void): void {
    const items = requirementInputs(this.requirements());
    // A new job with nothing picked needs no call.
    if (!this.isEditMode && items.length === 0) {
      done();
      return;
    }
    this.requirementService.replace(jobId, items).subscribe({
      next: () => done(),
      error: (err: unknown) => {
        this.toastService.error(extractServerErrorMessage(err, "The job was saved, but its credential requirements weren't. Open the job to try again."));
        done();
      },
    });
  }

  /** Closes the dialog by navigating back to the bare list route (or to the setup wizard it was opened from). */
  close(): void {
    this.router.navigate([this.fromSetup ? '/setup' : '/jobs']);
  }

  private applyTemplate(key: string): void {
    this.jobService
      .templates()
      .pipe(catchError(() => of<JobTemplate[]>([])))
      .subscribe((templates) => {
        const template = templates.find((t) => t.key === key);
        if (!template) {
          return;
        }
        this.form.patchValue({ title: template.title, description: template.description });
        this.templateExtras = { summary: template.summary, employmentType: template.employmentType };
      });
  }

  save(): void {
    if (this.saving() || this.managedBy()) {
      return;
    }
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const compensationError = this.validateCompensation();
    this.compensationError.set(compensationError);
    if (compensationError) {
      return;
    }

    const raw = this.form.getRawValue();
    const compensationMin = raw.compensationMin ?? null;
    const compensationMax = raw.compensationMax ?? null;
    const compensationCurrency = raw.compensationCurrency.trim() || null;
    const compensationPeriod = (raw.compensationPeriod ||
      null) as CompensationPeriodConstants | null;
    const description = raw.description.trim() || null;
    const location = raw.location.trim() || null;
    const color = raw.color || null;

    this.saving.set(true);

    if (this.isEditMode) {
      const payload: UpdateJobPayload = {
        title: raw.title,
        description,
        location,
        color,
        compensationMin,
        compensationMax,
        compensationCurrency,
        compensationPeriod,
        // Unchanged (no facility picked, or the one it already has) sends nothing, so a job with only the older text facility keeps it; clearing a linked facility says so.
        ...(this.facilityId() && this.facilityId() !== this.originalFacilityId ? { facilityId: this.facilityId() } : {}),
        ...(!this.facilityId() && this.originalFacilityId ? { clearFacility: true } : {}),
      };
      this.jobService.update(this.jobId!, payload).subscribe({
        next: () =>
          this.saveRequirements(this.jobId!, () => {
            this.saving.set(false);
            this.toastService.success('Job updated.');
            this.router.navigate(['/jobs']);
          }),
        error: (err: unknown) => {
          this.saving.set(false);
          this.toastService.error(
            extractServerErrorMessage(err, "Couldn't save the job. Please try again."),
          );
        },
      });
      return;
    }

    const payload: CreateJobPayload = {
      title: raw.title,
      pipelineId: raw.pipelineId || undefined,
      isConfidential: raw.isConfidential,
      description,
      location,
      color,
      compensationMin,
      compensationMax,
      compensationCurrency,
      compensationPeriod,
      ...(this.facilityId() ? { facilityId: this.facilityId() } : {}),
    };
    // Only a job started from a sample carries these (the form has no fields for them).
    if (this.templateExtras.summary !== null) {
      payload.summary = this.templateExtras.summary;
    }
    if (this.templateExtras.employmentType !== null) {
      payload.employmentType = this.templateExtras.employmentType;
    }
    this.jobService.create(payload).subscribe({
      next: (job) =>
        this.saveRequirements(job.id, () => {
          this.saving.set(false);
          this.toastService.success('Job created.');
          // Opened from the setup wizard: go back to it (it resumes at "Post it"), not to the scorecard builder.
          this.router.navigate(this.fromSetup ? ['/setup'] : ['/jobs', job.id, 'scorecard']);
        }),
      error: (err: unknown) => {
        this.saving.set(false);
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't save the job. Please try again."),
        );
      },
    });
  }

  /** Mirrors CreateJobModel/UpdateJobModel.Validate()'s server-side compensation rule
   * client-side: all four fields (min/max/currency/period) together, or all four blank, and
   * Min <= Max (equal explicitly allowed -- a fixed rate is a real posting shape) when all
   * four are set. Returns the inline message to show, or null when the compensation block is
   * valid. */
  private validateCompensation(): string | null {
    const raw = this.form.getRawValue();
    const filledCount = [
      raw.compensationMin !== null,
      raw.compensationMax !== null,
      raw.compensationCurrency.trim().length > 0,
      raw.compensationPeriod.length > 0,
    ].filter(Boolean).length;

    if (filledCount > 0 && filledCount < 4) {
      return 'Fill in all four compensation fields, or leave them all blank.';
    }
    if (filledCount === 4 && raw.compensationMin! > raw.compensationMax!) {
      return 'Minimum compensation must not be greater than maximum.';
    }
    return null;
  }
}
