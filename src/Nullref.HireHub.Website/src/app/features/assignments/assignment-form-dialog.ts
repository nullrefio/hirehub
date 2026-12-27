import { Component, EventEmitter, Input, OnInit, Output, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { AssignmentModel } from '../../api/models/assignment-model';
import { AssignmentRatePeriodConstants } from '../../api/models/assignment-rate-period-constants';
import { AssignmentSuggestionModel } from '../../api/models/assignment-suggestion-model';
import { FacilityModel } from '../../api/models/facility-model';
import { FacilityPickerComponent } from '../../shared/components/facility-picker/facility-picker';
import { ButtonComponent } from '../../shared/components/button/button';
import { FormFieldComponent } from '../../shared/components/form-field/form-field';
import { ModalComponent } from '../../shared/components/modal/modal';
import { ToastService } from '../../shared/notifications/toast.service';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { AssignmentService } from './assignment.service';

/**
 * Records an assignment by hand (for a Hired ticket whose job had no start date or duration) or edits an existing one (Chunk 54a). Editing never moves the end date: that is Extend or End early,
 * so the history stays truthful. Pay and bill rates are shown only to a viewer who holds ViewRates; the server enforces the same rule, so a hidden field here is a convenience, not the guard.
 */
@Component({
  selector: 'app-assignment-form-dialog',
  standalone: true,
  imports: [ReactiveFormsModule, ModalComponent, FormFieldComponent, ButtonComponent, FacilityPickerComponent],
  template: `
    <app-modal [title]="assignment ? 'Edit assignment' : 'Record assignment'" size="md" (closed)="closed.emit()">
      <form [formGroup]="form" (ngSubmit)="submit()" data-testid="assignment-form">
        <app-facility-picker label="Facility" [showLabel]="true" [value]="facilityId()" [legacyName]="facilityName()" (facilityChange)="onFacilityPicked($event)" />
        <app-form-field label="Shift">
          <input type="text" formControlName="shift" maxlength="200" aria-label="Shift" />
        </app-form-field>
        <app-form-field label="Start date" [error]="startError()">
          <input type="date" formControlName="startDate" aria-label="Start date" data-testid="form-start" />
        </app-form-field>
        @if (!assignment) {
          <app-form-field label="End date (last day, inclusive)" [error]="endError()">
            <input type="date" formControlName="endDate" aria-label="End date" data-testid="form-end" />
          </app-form-field>
        } @else {
          <p class="assignment-form__note">Ends {{ assignment.endDate }}. Use Extend or End early to change it.</p>
        }
        <app-form-field label="Guaranteed hours per week">
          <input type="number" min="0" max="168" step="0.5" formControlName="guaranteedHoursPerWeek" aria-label="Guaranteed hours per week" />
        </app-form-field>
        @if (canViewRates) {
          <fieldset class="assignment-form__rates" data-testid="form-rates">
            <legend>Rates (visible only with View Rates)</legend>
            <app-form-field label="Pay rate">
              <input type="number" min="0" step="0.01" formControlName="payRate" aria-label="Pay rate" />
            </app-form-field>
            <app-form-field label="Bill rate">
              <input type="number" min="0" step="0.01" formControlName="billRate" aria-label="Bill rate" />
            </app-form-field>
            <app-form-field label="Rates are" [error]="periodError()">
              <select formControlName="ratePeriod" aria-label="Rate period">
                <option value="">Choose…</option>
                <option [value]="Period.Hourly">Per hour</option>
                <option [value]="Period.Weekly">Per week</option>
              </select>
            </app-form-field>
          </fieldset>
        }
        @if (error()) {
          <p class="assignment-form__error" role="alert" data-testid="form-error">{{ error() }}</p>
        }
        <div class="modal-actions">
          <app-button type="button" variant="ghost" (clicked)="closed.emit()">Cancel</app-button>
          <app-button type="submit" [disabled]="saving()">{{ saving() ? 'Saving…' : assignment ? 'Save changes' : 'Record assignment' }}</app-button>
        </div>
      </form>
    </app-modal>
  `,
  styles: [
    `
      .assignment-form__note {
        margin: 0 0 var(--space-3, 0.75rem);
        color: var(--color-text-muted, #5b6472);
      }
      .assignment-form__rates {
        margin: 0 0 var(--space-3, 0.75rem);
        padding: var(--space-3, 0.75rem);
        border: 1px solid var(--color-border, #d0d5dd);
        border-radius: var(--radius-md, 6px);
      }
      .assignment-form__error {
        margin: 0 0 var(--space-3, 0.75rem);
        color: var(--color-danger, #b42318);
      }
    `,
  ],
})
export class AssignmentFormDialogComponent implements OnInit {
  /** Set to edit; leave out to record a new one. */
  @Input() assignment: AssignmentModel | null = null;
  @Input({ required: true }) ticketId!: string;
  /** What the job offers to pre-fill a new assignment with. */
  @Input() suggestion: AssignmentSuggestionModel | null = null;
  @Output() saved = new EventEmitter<AssignmentModel>();
  @Output() closed = new EventEmitter<void>();

  private readonly fb = inject(FormBuilder);
  private readonly service = inject(AssignmentService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);

  readonly Period = AssignmentRatePeriodConstants;
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly submitted = signal(false);

  /** Chunk 57a: the facility record picked, and the older text facility kept when none is picked. An edit replaces both, so the form always sends what it shows. */
  readonly facilityId = signal<string | null>(null);
  readonly facilityName = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    shift: [''],
    startDate: [''],
    endDate: [''],
    guaranteedHoursPerWeek: [null as number | null],
    payRate: [null as number | null],
    billRate: [null as number | null],
    ratePeriod: [''],
  });

  get canViewRates(): boolean {
    return this.auth.hasPermission(Permission.ViewRates);
  }

  ngOnInit(): void {
    const a = this.assignment;
    const s = this.suggestion;
    this.facilityId.set(a ? (a.facilityId ?? null) : (s?.facilityId ?? null));
    this.facilityName.set(a?.facility ?? s?.facility ?? null);
    this.form.patchValue({
      shift: a?.shift ?? s?.shift ?? '',
      startDate: a?.startDate ?? s?.startDate ?? '',
      endDate: s?.endDate ?? '',
      guaranteedHoursPerWeek: a?.guaranteedHoursPerWeek ?? null,
      payRate: a?.payRate ?? null,
      billRate: a?.billRate ?? null,
      ratePeriod: a?.ratePeriod ?? '',
    });
  }

  onFacilityPicked(facility: FacilityModel | null): void {
    this.facilityId.set(facility?.id ?? null);
    this.facilityName.set(facility?.name ?? null);
  }

  startError(): string | null {
    return this.submitted() && !this.form.controls.startDate.value ? 'Choose the start date.' : null;
  }

  endError(): string | null {
    if (!this.submitted() || this.assignment) return null;
    const { startDate, endDate } = this.form.getRawValue();
    if (!endDate) return 'Choose the end date.';
    return startDate && endDate <= startDate ? 'The end date must be after the start date.' : null;
  }

  periodError(): string | null {
    if (!this.submitted()) return null;
    const { payRate, billRate, ratePeriod } = this.form.getRawValue();
    return (payRate !== null || billRate !== null) && !ratePeriod ? 'Say whether the rates are per hour or per week.' : null;
  }

  submit(): void {
    this.submitted.set(true);
    if (this.saving() || this.startError() || this.endError() || this.periodError()) return;
    this.saving.set(true);
    this.error.set(null);

    const v = this.form.getRawValue();
    const details = {
      facility: this.facilityName()?.trim() || null,
      facilityId: this.facilityId(),
      shift: v.shift.trim() || null,
      startDate: v.startDate,
      guaranteedHoursPerWeek: v.guaranteedHoursPerWeek,
      // Without ViewRates the rate fields are not on the form; send nothing so the server (which refuses a rate without the permission) never sees one.
      ...(this.canViewRates
        ? { payRate: v.payRate, billRate: v.billRate, ratePeriod: (v.ratePeriod || null) as AssignmentRatePeriodConstants | null }
        : {}),
    };
    const request = this.assignment
      ? this.service.update(this.ticketId, details)
      : this.service.create(this.ticketId, { ...details, endDate: v.endDate });
    request.subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.toast.success(this.assignment ? 'Assignment updated.' : 'Assignment recorded.');
        this.saved.emit(saved);
      },
      error: (err) => {
        this.saving.set(false);
        this.error.set(extractServerErrorMessage(err, "Couldn't save the assignment."));
      },
    });
  }
}
