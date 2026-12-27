import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { catchError, finalize, of } from 'rxjs';
import { ButtonComponent } from '../../../shared/components/button/button';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { IconComponent } from '../../../shared/components/icon/icon';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { OutcomeReason } from '../../../shared/models/outcome-reason';
import { EmailTemplate } from '../../../shared/models/email-template';
import { OutcomeReasonService } from '../../../shared/services/outcome-reason.service';
import { EmailTemplateService } from '../../../shared/services/email-template.service';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { HintComponent } from '../../../shared/components/hint/hint';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/** The only two StageKindConstants members valid as an outcome-reason category — Hired and
 * every other member is rejected server-side (SaveOutcomeReasonModel.Validate,
 * TIER0-CHUNK9-SPEC.md §0 Decision 1). */
const REASON_STAGE_KINDS = [StageKindConstants.Rejected, StageKindConstants.Withdrawn] as const;

/**
 * Admin CRUD for OutcomeReasons (TIER0-CHUNK9-SPEC.md §8), gated by Permission.ManageOutcomeReasons
 * at the parent 'admin' route. Structured like CustomFieldsComponent: a signal-based list plus
 * showForm/editingId toggling an inline create/edit form, rather than a modal.
 */
@Component({
  selector: 'app-outcome-reasons',
  standalone: true,
  imports: [PageHelpComponent, ReactiveFormsModule, IconComponent, ButtonComponent, ModalComponent, FormFieldComponent, SkeletonTableComponent, HintComponent],
  templateUrl: './outcome-reasons.html',
  styleUrl: './outcome-reasons.scss',
})
export class OutcomeReasonsComponent {
  private readonly fb = inject(FormBuilder);
  private readonly outcomeReasonService = inject(OutcomeReasonService);
  private readonly emailTemplateService = inject(EmailTemplateService);
  private readonly toastService = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);

  readonly stageKinds = REASON_STAGE_KINDS;
  readonly loading = signal(true);
  readonly reasons = signal<OutcomeReason[]>([]);
  readonly emailTemplates = signal<EmailTemplate[]>([]);
  readonly showForm = signal(false);
  /** True while a create/update request is in flight; blocks double submit. */
  readonly saving = signal(false);
  /** Set while editing an existing reason; null while creating a new one. */
  readonly editingId = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    name: ['', Validators.required],
    stageKind: [StageKindConstants.Rejected as StageKindConstants, Validators.required],
    defaultEmailTemplateId: [''],
  });

  constructor() {
    this.outcomeReasonService
      .list()
      .pipe(catchError(() => of<OutcomeReason[]>([])))
      .subscribe((reasons) => {
        this.reasons.set(reasons);
        this.loading.set(false);
      });

    this.emailTemplateService
      .list()
      .pipe(catchError(() => of<EmailTemplate[]>([])))
      .subscribe((templates) => this.emailTemplates.set(templates));
  }

  templateName(id: string | null | undefined): string {
    if (!id) return '—';
    return this.emailTemplates().find((t) => t.id === id)?.name ?? '—';
  }

  startCreate(): void {
    this.editingId.set(null);
    this.form.reset({ name: '', stageKind: StageKindConstants.Rejected, defaultEmailTemplateId: '' });
    this.showForm.set(true);
  }

  startEdit(reason: OutcomeReason): void {
    this.editingId.set(reason.id);
    this.form.reset({
      name: reason.name,
      stageKind: reason.stageKind,
      defaultEmailTemplateId: reason.defaultEmailTemplateId ?? '',
    });
    this.showForm.set(true);
  }

  cancel(): void {
    this.showForm.set(false);
    this.editingId.set(null);
  }

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    if (this.saving()) {
      return;
    }
    this.saving.set(true);

    const raw = this.form.getRawValue();
    const payload = {
      name: raw.name,
      stageKind: raw.stageKind,
      defaultEmailTemplateId: raw.defaultEmailTemplateId || null,
    };
    const editingId = this.editingId();

    if (editingId) {
      this.outcomeReasonService.update(editingId, payload).pipe(finalize(() => this.saving.set(false))).subscribe({
        next: (updated) => {
          this.reasons.update((reasons) =>
            reasons.map((reason) => (reason.id === updated.id ? updated : reason)),
          );
          this.toastService.success('Reason updated.');
          this.cancel();
        },
        error: (err) =>
          this.toastService.error(extractServerErrorMessage(err, "Couldn't update reason. Please try again.")),
      });
      return;
    }

    this.outcomeReasonService.create(payload).pipe(finalize(() => this.saving.set(false))).subscribe({
      next: (created) => {
        this.reasons.update((reasons) => [...reasons, created]);
        this.toastService.success('Reason created.');
        this.cancel();
      },
      error: (err) =>
        this.toastService.error(extractServerErrorMessage(err, "Couldn't create reason. Please try again.")),
    });
  }

  async remove(reason: OutcomeReason): Promise<void> {
    if (!(await this.confirmService.confirmDelete(`outcome reason "${reason.name}"`))) {
      return;
    }
    const previous = this.reasons();
    this.reasons.update((reasons) => reasons.filter((r) => r.id !== reason.id));

    this.outcomeReasonService.delete(reason.id).subscribe({
      next: () => this.toastService.success(`Deleted "${reason.name}".`),
      error: (err) => {
        this.reasons.set(previous);
        this.toastService.error(extractServerErrorMessage(err, `Couldn't delete "${reason.name}". Please try again.`));
      },
    });
  }
}
