import { Component, EventEmitter, Input, OnInit, Output, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { AssignmentModel } from '../../api/models/assignment-model';
import { ButtonComponent } from '../../shared/components/button/button';
import { FormFieldComponent } from '../../shared/components/form-field/form-field';
import { ModalComponent } from '../../shared/components/modal/modal';
import { ToastService } from '../../shared/notifications/toast.service';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { AssignmentService } from './assignment.service';
import { earliestExtension, suggestedExtension } from './assignment-view';

/** What the dialog needs of an assignment: the full model, or the few fields a timeline bar carries (Chunk 54b). */
export type ExtendTarget = Pick<AssignmentModel, 'ticketId' | 'candidateName' | 'jobTitle' | 'endDate'>;

/**
 * "Extend assignment" (Chunk 54a): a new, later end date and an optional note. The server keeps the history (who, when, the previous end) and refuses a date that is not
 * after the current end (422 `extend_not_forward`); this dialog checks the same thing first so the person sees the problem next to the field.
 *
 * Chunk 62a: with ViewRates the form also takes a new pay and/or bill rate; the server stores the previous and new rate on the extension so the spread report uses the right rate for each period.
 *
 * Chunk 54b: the timeline opens it with `proposedEndDate`, the date a bar's end was dragged to. That only pre-fills the field; nothing is saved until the person presses Extend.
 */
@Component({
  selector: 'app-extend-assignment-dialog',
  standalone: true,
  imports: [ReactiveFormsModule, ModalComponent, FormFieldComponent, ButtonComponent],
  template: `
    <app-modal title="Extend assignment" [subtitle]="assignment.candidateName + ' · ' + assignment.jobTitle" size="sm" (closed)="closed.emit()">
      <form [formGroup]="form" (ngSubmit)="submit()" data-testid="extend-form">
        <p class="extend__current">Currently ends {{ assignment.endDate }}.</p>
        <app-form-field label="New end date" [error]="dateError()">
          <input type="date" formControlName="newEndDate" [min]="min" aria-label="New end date" data-testid="extend-date" />
        </app-form-field>
        @if (canViewRates) {
          <fieldset class="extend__rates" data-testid="extend-rates">
            <legend>New rates for the extension (optional, visible only with View Rates)</legend>
            <app-form-field label="New pay rate" hint="Leave blank to keep the current rate. The change applies from the extension, and the old rate stays in the history.">
              <input type="number" min="0" step="0.01" formControlName="newPayRate" aria-label="New pay rate" data-testid="extend-pay" />
            </app-form-field>
            <app-form-field label="New bill rate">
              <input type="number" min="0" step="0.01" formControlName="newBillRate" aria-label="New bill rate" data-testid="extend-bill" />
            </app-form-field>
          </fieldset>
        }
        <app-form-field label="Note (optional)" hint="Why it is being extended. Kept in the assignment's history.">
          <textarea formControlName="note" rows="3" maxlength="500" aria-label="Extension note"></textarea>
        </app-form-field>
        @if (error()) {
          <p class="extend__error" role="alert" data-testid="extend-error">{{ error() }}</p>
        }
        <div class="modal-actions">
          <app-button type="button" variant="ghost" (clicked)="closed.emit()">Cancel</app-button>
          <app-button type="submit" [disabled]="saving()">{{ saving() ? 'Extending…' : 'Extend' }}</app-button>
        </div>
      </form>
    </app-modal>
  `,
  styles: [
    `
      .extend__current {
        margin: 0 0 var(--space-3, 0.75rem);
        color: var(--color-text-muted, #5b6472);
      }
      .extend__rates {
        margin: 0 0 var(--space-3, 0.75rem);
        padding: 0;
        border: 0;
      }
      .extend__error {
        margin: 0 0 var(--space-3, 0.75rem);
        color: var(--color-danger, #b42318);
      }
    `,
  ],
})
export class ExtendAssignmentDialogComponent implements OnInit {
  @Input({ required: true }) assignment!: ExtendTarget;
  /** A date to pre-fill instead of the four-week suggestion (the timeline's drag). Ignored unless it is after the current end. */
  @Input() proposedEndDate: string | null = null;
  @Output() extended = new EventEmitter<AssignmentModel>();
  @Output() closed = new EventEmitter<void>();

  private readonly fb = inject(FormBuilder);
  private readonly service = inject(AssignmentService);
  private readonly toast = inject(ToastService);
  private readonly auth = inject(AuthService);

  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly submitted = signal(false);

  readonly form = this.fb.nonNullable.group({
    newEndDate: ['', Validators.required],
    note: ['', Validators.maxLength(500)],
    newPayRate: [null as number | null, [Validators.min(0), Validators.max(100000)]],
    newBillRate: [null as number | null, [Validators.min(0), Validators.max(100000)]],
  });

  min = '';

  /** The rate fields are on the form only for a viewer who holds ViewRates; the server refuses a rate from anyone else. */
  get canViewRates(): boolean {
    return this.auth.hasPermission(Permission.ViewRates);
  }

  ngOnInit(): void {
    this.min = earliestExtension(this.assignment);
    const proposed = this.proposedEndDate && this.proposedEndDate >= this.min ? this.proposedEndDate : null;
    this.form.patchValue({ newEndDate: proposed ?? suggestedExtension(this.assignment) });
  }

  /** Shown after a submit attempt: empty, or not after the current end. */
  dateError(): string | null {
    if (!this.submitted()) return null;
    const value = this.form.controls.newEndDate.value;
    if (!value) return 'Choose the new end date.';
    if (value < this.min) return `The new end date must be after ${this.assignment.endDate}.`;
    return null;
  }

  submit(): void {
    this.submitted.set(true);
    if (this.dateError() || this.form.invalid || this.saving()) return;
    this.saving.set(true);
    this.error.set(null);
    const { newEndDate, note, newPayRate, newBillRate } = this.form.getRawValue();
    // Rates are sent only when the person typed one (and can see rates), so an ordinary extension is unchanged on the wire.
    const rates = this.canViewRates ? { ...(newPayRate !== null && newPayRate !== undefined ? { newPayRate } : {}), ...(newBillRate !== null && newBillRate !== undefined ? { newBillRate } : {}) } : {};
    this.service.extend(this.assignment.ticketId, { newEndDate, note: note.trim() || null, ...rates }).subscribe({
      next: (updated) => {
        this.saving.set(false);
        this.toast.success(`Extended to ${updated.endDate}.`);
        this.extended.emit(updated);
      },
      error: (err) => {
        this.saving.set(false);
        this.error.set(extractServerErrorMessage(err, "Couldn't extend the assignment."));
      },
    });
  }
}
