import { Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { catchError, finalize, of, startWith } from 'rxjs';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ButtonComponent } from '../../../shared/components/button/button';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { IconComponent } from '../../../shared/components/icon/icon';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { EmailTemplate } from '../../../shared/models/email-template';
import { EmailTemplateService } from '../../../shared/services/email-template.service';
import { HintComponent } from '../../../shared/components/hint/hint';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';
import { CompanyService } from '../company/company.service';

/** Same token grammar the server allow-list (EmailTemplateTokens) and ticket-detail use. */
const TOKEN_PATTERN = /\{\{\s*([a-zA-Z0-9_.]+)\s*\}\}/g;

/** Sample values for every allowed token (EmailTemplateTokens.Allowed). company.name is
 * overridden with the real tenant company name when it loads. */
export const EMAIL_PREVIEW_SAMPLES: Readonly<Record<string, string>> = {
  'candidate.first_name': 'Alex',
  'candidate.last_name': 'Morgan',
  'job.title': 'Senior Software Engineer',
  'company.name': 'Acme Corp',
};

/**
 * Admin CRUD for EmailTemplates (TIER0-CHUNK9-SPEC.md §8), gated by Permission.ManageOutcomeReasons
 * at the parent 'admin' route. Structured like CustomFieldsComponent: a signal-based list plus
 * showForm/editingId toggling an inline create/edit form, rather than a modal.
 */
@Component({
  selector: 'app-email-templates',
  standalone: true,
  imports: [PageHelpComponent, ReactiveFormsModule, IconComponent, ButtonComponent, ModalComponent, FormFieldComponent, SkeletonTableComponent, HintComponent],
  templateUrl: './email-templates.html',
  styleUrl: './email-templates.scss',
})
export class EmailTemplatesComponent {
  private readonly fb = inject(FormBuilder);
  private readonly emailTemplateService = inject(EmailTemplateService);
  private readonly toastService = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);
  private readonly companyService = inject(CompanyService);

  readonly loading = signal(true);
  readonly templates = signal<EmailTemplate[]>([]);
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

  /** Real tenant company name for the preview; empty until loaded (or if the load fails), in
   * which case the sample company name is used. */
  readonly companyName = signal('');

  private readonly formValue = toSignal(
    this.form.valueChanges.pipe(startWith(this.form.getRawValue()), takeUntilDestroyed()),
    { initialValue: this.form.getRawValue() },
  );

  readonly previewSubject = computed(() => this.renderPreview(this.formValue().subject ?? ''));
  readonly previewBody = computed(() => this.renderPreview(this.formValue().body ?? ''));

  constructor() {
    this.companyService
      .get()
      .pipe(catchError(() => of(null)))
      .subscribe((company) => this.companyName.set(company?.name?.trim() ?? ''));

    this.emailTemplateService
      .list()
      .pipe(catchError(() => of<EmailTemplate[]>([])))
      .subscribe((templates) => {
        this.templates.set(templates);
        this.loading.set(false);
      });
  }

  /** Substitutes every allowed {{token}} with a sample value (company.name with the real tenant
   * company name when known) so the preview never renders blank placeholders. A token outside
   * the allow-list is left as literal text, matching the server's rendering. */
  renderPreview(text: string): string {
    const values: Record<string, string> = {
      ...EMAIL_PREVIEW_SAMPLES,
      'company.name': this.companyName() || EMAIL_PREVIEW_SAMPLES['company.name'],
    };
    return text.replace(TOKEN_PATTERN, (match, token: string) =>
      Object.prototype.hasOwnProperty.call(values, token) ? values[token] : match,
    );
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

  startEdit(template: EmailTemplate): void {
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
      this.emailTemplateService.update(editingId, value).pipe(finalize(() => this.saving.set(false))).subscribe({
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

    this.emailTemplateService.create(value).pipe(finalize(() => this.saving.set(false))).subscribe({
      next: (created) => {
        this.templates.update((templates) => [...templates, created]);
        this.toastService.success('Template created.');
        this.cancel();
      },
      error: (err) =>
        this.toastService.error(extractServerErrorMessage(err, "Couldn't create template. Please try again.")),
    });
  }

  async remove(template: EmailTemplate): Promise<void> {
    if (!(await this.confirmService.confirmDelete(`email template "${template.name}"`))) {
      return;
    }
    const previous = this.templates();
    this.templates.update((templates) => templates.filter((t) => t.id !== template.id));

    this.emailTemplateService.delete(template.id).subscribe({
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
