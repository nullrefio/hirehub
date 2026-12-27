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
import { OfferLetterTemplate } from '../../../shared/models/offer-letter-template';
import { OfferLetterTemplateService } from '../../../shared/services/offer-letter-template.service';
import { HintComponent } from '../../../shared/components/hint/hint';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/**
 * Admin CRUD for OfferLetterTemplates (TIER0-CHUNK11B-SPEC.md §7), gated by Permission.ExtendOffer
 * at the parent 'admin' route. Structured like EmailTemplatesComponent: a signal-based list plus
 * showForm/editingId toggling an inline create/edit form, rather than a modal.
 */
@Component({
  selector: 'app-offer-letter-templates',
  standalone: true,
  imports: [PageHelpComponent, ReactiveFormsModule, IconComponent, ButtonComponent, ModalComponent, FormFieldComponent, SkeletonTableComponent, HintComponent],
  templateUrl: './offer-letter-templates.html',
  styleUrl: './offer-letter-templates.scss',
})
export class OfferLetterTemplatesComponent {
  private readonly fb = inject(FormBuilder);
  private readonly offerLetterTemplateService = inject(OfferLetterTemplateService);
  private readonly toastService = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);

  readonly loading = signal(true);
  readonly templates = signal<OfferLetterTemplate[]>([]);
  readonly showForm = signal(false);
  /** True while a create/update request is in flight; blocks double submit. */
  readonly saving = signal(false);
  /** Set while editing an existing template; null while creating a new one. */
  readonly editingId = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    name: ['', Validators.required],
    subject: ['', Validators.required],
    body: ['', Validators.required],
  });

  constructor() {
    this.offerLetterTemplateService
      .list()
      .pipe(catchError(() => of<OfferLetterTemplate[]>([])))
      .subscribe((templates) => {
        this.templates.set(templates);
        this.loading.set(false);
      });
  }

  /** Body truncated for the list column — the full text is only edited via the form. */
  bodyPreview(body: string): string {
    const oneLine = body.replace(/\s+/g, ' ').trim();
    return oneLine.length > 80 ? `${oneLine.slice(0, 80)}…` : oneLine;
  }

  startCreate(): void {
    this.editingId.set(null);
    this.form.reset({ name: '', subject: '', body: '' });
    this.showForm.set(true);
  }

  startEdit(template: OfferLetterTemplate): void {
    this.editingId.set(template.id);
    this.form.reset({ name: template.name, subject: template.subject, body: template.body });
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
      this.offerLetterTemplateService.update(editingId, value).pipe(finalize(() => this.saving.set(false))).subscribe({
        next: (updated) => {
          this.templates.update((templates) =>
            templates.map((template) => (template.id === updated.id ? updated : template)),
          );
          this.toastService.success('Template updated.');
          this.cancel();
        },
        error: (err) =>
          this.toastService.error(extractServerErrorMessage(err, "Couldn't update template. Please try again.")),
      });
      return;
    }

    this.offerLetterTemplateService.create(value).pipe(finalize(() => this.saving.set(false))).subscribe({
      next: (created) => {
        this.templates.update((templates) => [...templates, created]);
        this.toastService.success('Template created.');
        this.cancel();
      },
      error: (err) =>
        this.toastService.error(extractServerErrorMessage(err, "Couldn't create template. Please try again.")),
    });
  }

  async remove(template: OfferLetterTemplate): Promise<void> {
    if (!(await this.confirmService.confirmDelete(`offer letter template "${template.name}"`))) {
      return;
    }
    const previous = this.templates();
    this.templates.update((templates) => templates.filter((t) => t.id !== template.id));

    this.offerLetterTemplateService.delete(template.id).subscribe({
      next: () => this.toastService.success(`Deleted "${template.name}".`),
      error: (err) => {
        this.templates.set(previous);
        this.toastService.error(
          extractServerErrorMessage(err, `Couldn't delete "${template.name}". Please try again.`),
        );
      },
    });
  }
}
