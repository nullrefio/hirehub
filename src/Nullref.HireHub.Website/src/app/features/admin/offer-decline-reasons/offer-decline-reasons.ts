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
import { OfferDeclineReason } from '../../../shared/models/offer-decline-reason';
import { OfferDeclineReasonService } from '../../../shared/services/offer-decline-reason.service';
import { HintComponent } from '../../../shared/components/hint/hint';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/**
 * Admin CRUD for OfferDeclineReasons (TIER0-CHUNK11B-SPEC.md §7), gated by Permission.ExtendOffer
 * at the parent 'admin' route. Structured like OutcomeReasonsComponent, but simpler — this model
 * is just { id, name }, no stageKind or default-template picker. Signal-based list plus
 * showForm/editingId toggling an inline create/edit form, rather than a modal.
 */
@Component({
  selector: 'app-offer-decline-reasons',
  standalone: true,
  imports: [PageHelpComponent, ReactiveFormsModule, IconComponent, ButtonComponent, ModalComponent, FormFieldComponent, SkeletonTableComponent, HintComponent],
  templateUrl: './offer-decline-reasons.html',
  styleUrl: './offer-decline-reasons.scss',
})
export class OfferDeclineReasonsComponent {
  private readonly fb = inject(FormBuilder);
  private readonly offerDeclineReasonService = inject(OfferDeclineReasonService);
  private readonly toastService = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);

  readonly loading = signal(true);
  readonly reasons = signal<OfferDeclineReason[]>([]);
  readonly showForm = signal(false);
  /** True while a create/update request is in flight; blocks double submit. */
  readonly saving = signal(false);
  /** Set while editing an existing reason; null while creating a new one. */
  readonly editingId = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    name: ['', Validators.required],
  });

  constructor() {
    this.offerDeclineReasonService
      .list()
      .pipe(catchError(() => of<OfferDeclineReason[]>([])))
      .subscribe((reasons) => {
        this.reasons.set(reasons);
        this.loading.set(false);
      });
  }

  startCreate(): void {
    this.editingId.set(null);
    this.form.reset({ name: '' });
    this.showForm.set(true);
  }

  startEdit(reason: OfferDeclineReason): void {
    this.editingId.set(reason.id);
    this.form.reset({ name: reason.name });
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

    const value = this.form.getRawValue();
    const editingId = this.editingId();

    if (editingId) {
      this.offerDeclineReasonService.update(editingId, value).pipe(finalize(() => this.saving.set(false))).subscribe({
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

    this.offerDeclineReasonService.create(value).pipe(finalize(() => this.saving.set(false))).subscribe({
      next: (created) => {
        this.reasons.update((reasons) => [...reasons, created]);
        this.toastService.success('Reason created.');
        this.cancel();
      },
      error: (err) =>
        this.toastService.error(extractServerErrorMessage(err, "Couldn't create reason. Please try again.")),
    });
  }

  async remove(reason: OfferDeclineReason): Promise<void> {
    if (!(await this.confirmService.confirmDelete(`offer decline reason "${reason.name}"`))) {
      return;
    }
    const previous = this.reasons();
    this.reasons.update((reasons) => reasons.filter((r) => r.id !== reason.id));

    this.offerDeclineReasonService.delete(reason.id).subscribe({
      next: () => this.toastService.success(`Deleted "${reason.name}".`),
      error: (err) => {
        this.reasons.set(previous);
        this.toastService.error(extractServerErrorMessage(err, `Couldn't delete "${reason.name}". Please try again.`));
      },
    });
  }
}
