import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { catchError, finalize, of } from 'rxjs';
import { ButtonComponent } from '../../../shared/components/button/button';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { ToggleComponent } from '../../../shared/components/toggle/toggle';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { IconComponent } from '../../../shared/components/icon/icon';
import { CUSTOM_FIELD_TYPES, CustomField, supportsGhostText } from '../../../shared/models/custom-field';
import { CustomFieldService } from './custom-field.service';
import { HintComponent } from '../../../shared/components/hint/hint';
import { usePageTour } from '../../../shared/tours';
import { ADMIN_SETUP_TOUR } from './custom-fields.tour';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

@Component({
  selector: 'app-custom-fields',
  standalone: true,
  imports: [PageHelpComponent, ReactiveFormsModule, IconComponent, ButtonComponent, ModalComponent, FormFieldComponent, ToggleComponent, SkeletonTableComponent, HintComponent],
  templateUrl: './custom-fields.html',
  styleUrl: './custom-fields.scss',
})
export class CustomFieldsComponent {
  private readonly fb = inject(FormBuilder);
  private readonly customFieldService = inject(CustomFieldService);
  private readonly toastService = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);

  readonly fieldTypes = CUSTOM_FIELD_TYPES;
  readonly fields = signal<CustomField[]>([]);
  readonly loading = signal(true);
  readonly showForm = signal(false);
  /** True while a create/update request is in flight; blocks double submit. */
  readonly saving = signal(false);
  /** Set while editing an existing field; null while creating a new one. */
  readonly editingId = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    name: ['', Validators.required],
    type: ['Text' as CustomField['type'], Validators.required],
    isRequired: [false],
    displayOrder: [0],
    ghostText: [''],
  });

  constructor() {
    usePageTour(ADMIN_SETUP_TOUR);
    this.customFieldService
      .list()
      .pipe(catchError(() => of<CustomField[]>([])))
      .subscribe((fields) => {
        this.fields.set(fields);
        this.loading.set(false);
      });
  }

  /** Sample value shown in the "preview" column so admins can see how a field's
   * type will render on a ticket before saving it. */
  previewValueFor(type: CustomField['type']): string {
    switch (type) {
      case 'Text':
        return 'Sample text';
      case 'Multiline':
        return 'Sample multi-\nline text';
      case 'Date':
        return new Date().toLocaleDateString();
      case 'DateTime':
        return new Date().toLocaleString();
      case 'Numeric':
        return '42';
    }
  }

  get formPreviewValue(): string {
    return this.previewValueFor(this.form.getRawValue().type);
  }

  /** Whether the chosen type's input can show ghost text (hides the editor input otherwise). */
  supportsGhostText(type: CustomField['type']): boolean {
    return supportsGhostText(type);
  }

  /** The trimmed ghost text to preview as the input's placeholder, or null when none applies. */
  get previewGhostText(): string | null {
    const { type, ghostText } = this.form.getRawValue();
    const trimmed = (ghostText ?? '').trim();
    return supportsGhostText(type) && trimmed ? trimmed : null;
  }

  /** `type` attribute of the real input the field will render as (Multiline uses a textarea). */
  get previewInputType(): string {
    switch (this.form.getRawValue().type) {
      case 'Date':
        return 'date';
      case 'DateTime':
        return 'datetime-local';
      case 'Numeric':
        return 'number';
      default:
        return 'text';
    }
  }

  /** Value for the preview control: empty while a ghost text is being previewed (so the
   * placeholder is visible), otherwise a sample value valid for the control's input type. */
  get previewControlValue(): string {
    if (this.previewGhostText) {
      return '';
    }
    const now = new Date();
    const pad = (n: number) => String(n).padStart(2, '0');
    const isoDate = `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
    switch (this.form.getRawValue().type) {
      case 'Date':
        return isoDate;
      case 'DateTime':
        return `${isoDate}T${pad(now.getHours())}:${pad(now.getMinutes())}`;
      default:
        return this.formPreviewValue;
    }
  }

  startCreate(): void {
    this.editingId.set(null);
    this.form.reset({ name: '', type: 'Text', isRequired: false, displayOrder: this.fields().length, ghostText: '' });
    this.showForm.set(true);
  }

  startEdit(field: CustomField): void {
    this.editingId.set(field.id);
    this.form.reset({
      name: field.name,
      type: field.type,
      isRequired: field.isRequired,
      displayOrder: field.displayOrder,
      ghostText: field.ghostText ?? '',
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

    const { ghostText, ...rest } = this.form.getRawValue();
    // Trimmed; blank (or a type that cannot show a placeholder) is sent as null = "no ghost text".
    const value = { ...rest, ghostText: supportsGhostText(rest.type) ? ghostText.trim() || null : null };
    const editingId = this.editingId();

    if (editingId) {
      const isConfidential = this.fields().find((f) => f.id === editingId)?.isConfidential;
      this.customFieldService.update({ id: editingId, ...value, isConfidential }).pipe(finalize(() => this.saving.set(false))).subscribe({
        next: (updated) => {
          this.fields.update((fields) =>
            fields.map((field) => (field.id === updated.id ? updated : field)),
          );
          this.toastService.success('Field updated.');
          this.cancel();
        },
        error: (err) =>
          this.toastService.error(extractServerErrorMessage(err, "Couldn't update field. Please try again.")),
      });
      return;
    }

    this.customFieldService.create(value).pipe(finalize(() => this.saving.set(false))).subscribe({
      next: (created) => {
        this.fields.update((fields) => [...fields, created]);
        this.toastService.success('Field created.');
        this.cancel();
      },
      error: (err) =>
        this.toastService.error(extractServerErrorMessage(err, "Couldn't create field. Please try again.")),
    });
  }

  async remove(field: CustomField): Promise<void> {
    if (!(await this.confirmService.confirmDelete(`field "${field.name}"`))) {
      return;
    }
    const previous = this.fields();
    this.fields.update((fields) => fields.filter((f) => f.id !== field.id));

    this.customFieldService.delete(field.id).subscribe({
      next: () => this.toastService.success(`Deleted "${field.name}".`),
      error: (err) => {
        this.fields.set(previous);
        this.toastService.error(
          extractServerErrorMessage(err, `Couldn't delete "${field.name}". Please try again.`),
        );
      },
    });
  }
}
