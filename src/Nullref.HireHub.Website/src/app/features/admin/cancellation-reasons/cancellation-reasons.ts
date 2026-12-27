import { Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { finalize } from 'rxjs';
import { AssignmentCancelledByConstants } from '../../../api/models/assignment-cancelled-by-constants';
import { AssignmentCancellationReasonModel } from '../../../api/models/assignment-cancellation-reason-model';
import { SaveAssignmentCancellationReasonModel } from '../../../api/models/save-assignment-cancellation-reason-model';
import { AssignmentCancellationReasonService } from '../../../api/services/assignment-cancellation-reason.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { HintComponent } from '../../../shared/components/hint/hint';
import { IconComponent } from '../../../shared/components/icon/icon';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/** Chunk 67a: the words for the party a reason usually belongs to ("" is the select's "no usual party"). */
export const PARTY_WORDS: Record<AssignmentCancelledByConstants, string> = {
  [AssignmentCancelledByConstants.Clinician]: 'Clinician',
  [AssignmentCancelledByConstants.Facility]: 'Facility',
  [AssignmentCancelledByConstants.Agency]: 'Agency',
};

/**
 * Chunk 67a: Admin > Cancellation reasons, the list a recruiter picks from when they cancel a placement or end one early. Add, rename, change the usual party (it only pre-selects "Who called it off?"), set the sort order
 * and retire (or bring back) a reason. A reason is never deleted: placements already closed keep pointing at it, and the fall-off report groups by it. Same shape as the offer decline reasons page; needs Manage Outcome Reasons
 * (the API enforces it, and the page says so when it refuses).
 */
@Component({
  selector: 'app-cancellation-reasons',
  standalone: true,
  imports: [PageHelpComponent, ReactiveFormsModule, IconComponent, ButtonComponent, ModalComponent, FormFieldComponent, SkeletonTableComponent, HintComponent],
  templateUrl: './cancellation-reasons.html',
  styleUrl: './cancellation-reasons.scss',
})
export class CancellationReasonsComponent {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(AssignmentCancellationReasonService);
  private readonly toast = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);

  readonly parties = Object.entries(PARTY_WORDS).map(([value, label]) => ({ value: value as AssignmentCancelledByConstants, label }));
  readonly partyWords = PARTY_WORDS;

  readonly loading = signal(true);
  readonly loadError = signal<string | null>(null);
  readonly reasons = signal<AssignmentCancellationReasonModel[]>([]);
  readonly showForm = signal(false);
  readonly saving = signal(false);
  /** Set while editing an existing reason; null while adding one. */
  readonly editingId = signal<string | null>(null);

  readonly sorted = computed(() => [...this.reasons()].sort((a, b) => Number(b.isActive) - Number(a.isActive) || a.sortOrder - b.sortOrder || a.name.localeCompare(b.name)));

  readonly form = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(200)]],
    defaultCancelledBy: ['' as AssignmentCancelledByConstants | ''],
    sortOrder: [0, [Validators.required, Validators.min(0), Validators.max(999)]],
    isActive: [true],
  });

  constructor() {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.loadError.set(null);
    this.api.apiV1AssignmentCancellationReasonsGet({ includeInactive: true }).subscribe({
      next: (res) => {
        this.reasons.set(res.items);
        this.loading.set(false);
      },
      error: (err) => {
        this.reasons.set([]);
        this.loadError.set(extractServerErrorMessage(err, 'The cancellation reasons could not be loaded. Manage Outcome Reasons is needed to change them.'));
        this.loading.set(false);
      },
    });
  }

  startCreate(): void {
    this.editingId.set(null);
    const next = this.reasons().reduce((max, r) => Math.max(max, r.sortOrder), 0) + 10;
    this.form.reset({ name: '', defaultCancelledBy: '', sortOrder: Math.min(999, next), isActive: true });
    this.showForm.set(true);
  }

  startEdit(reason: AssignmentCancellationReasonModel): void {
    this.editingId.set(reason.id);
    this.form.reset({ name: reason.name, defaultCancelledBy: reason.defaultCancelledBy ?? '', sortOrder: reason.sortOrder, isActive: reason.isActive });
    this.showForm.set(true);
  }

  cancel(): void {
    this.showForm.set(false);
    this.editingId.set(null);
  }

  private body(reason: AssignmentCancellationReasonModel, over: Partial<SaveAssignmentCancellationReasonModel> = {}): SaveAssignmentCancellationReasonModel {
    return { name: reason.name, defaultCancelledBy: reason.defaultCancelledBy ?? null, sortOrder: reason.sortOrder, isActive: reason.isActive, ...over };
  }

  submit(): void {
    if (this.form.invalid || !this.form.controls.name.value.trim()) {
      this.form.markAllAsTouched();
      return;
    }
    if (this.saving()) return;
    this.saving.set(true);

    const value = this.form.getRawValue();
    const body: SaveAssignmentCancellationReasonModel = {
      name: value.name.trim(),
      defaultCancelledBy: value.defaultCancelledBy || null,
      sortOrder: Number(value.sortOrder),
      isActive: value.isActive,
    };
    const editingId = this.editingId();

    if (editingId) {
      this.api
        .apiV1AssignmentCancellationReasonsIdPut({ id: editingId, body })
        .pipe(finalize(() => this.saving.set(false)))
        .subscribe({
          next: (updated) => {
            this.reasons.update((list) => list.map((r) => (r.id === updated.id ? updated : r)));
            this.toast.success('Reason updated.');
            this.cancel();
          },
          error: (err) => this.toast.error(extractServerErrorMessage(err, "Couldn't update the reason. Please try again.")),
        });
      return;
    }

    this.api
      .apiV1AssignmentCancellationReasonsPost({ body })
      .pipe(finalize(() => this.saving.set(false)))
      .subscribe({
        next: (created) => {
          this.reasons.update((list) => [...list, created]);
          this.toast.success('Reason added.');
          this.cancel();
        },
        error: (err) => this.toast.error(extractServerErrorMessage(err, "Couldn't add the reason. Please try again.")),
      });
  }

  /** Retire hides the reason from the cancel and end-early dialogs; closed placements keep it. Bringing it back needs no confirmation. */
  async setActive(reason: AssignmentCancellationReasonModel, active: boolean): Promise<void> {
    if (!active) {
      const ok = await this.confirmService.confirm({
        title: 'Retire this reason?',
        message: `"${reason.name}" will no longer be offered when a placement is cancelled or ended early. Placements already closed with it keep it, and you can bring it back later.`,
        confirmLabel: 'Retire',
        destructive: true,
      });
      if (!ok) return;
    }
    this.api.apiV1AssignmentCancellationReasonsIdPut({ id: reason.id, body: this.body(reason, { isActive: active }) }).subscribe({
      next: (updated) => {
        this.reasons.update((list) => list.map((r) => (r.id === updated.id ? updated : r)));
        this.toast.success(active ? `"${reason.name}" is back in the list.` : `"${reason.name}" retired.`);
      },
      error: (err) => this.toast.error(extractServerErrorMessage(err, `Couldn't change "${reason.name}". Please try again.`)),
    });
  }
}
