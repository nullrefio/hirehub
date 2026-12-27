import { Component, EventEmitter, Input, OnInit, Output, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { AssignmentCancelledByConstants } from '../../api/models/assignment-cancelled-by-constants';
import { AssignmentCancellationReasonModel } from '../../api/models/assignment-cancellation-reason-model';
import { AssignmentModel } from '../../api/models/assignment-model';
import { AssignmentCancellationReasonService } from '../../api/services/assignment-cancellation-reason.service';
import { ButtonComponent } from '../../shared/components/button/button';
import { FormFieldComponent } from '../../shared/components/form-field/form-field';
import { ModalComponent } from '../../shared/components/modal/modal';
import { ToastService } from '../../shared/notifications/toast.service';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { AssignmentService } from './assignment.service';
import { addDays, validLastDay } from './assignment-view';

export type EndAssignmentMode = 'end-early' | 'cancel';

/** Chunk 67a: the three parties that can call a placement off, in the order the radio group lists them. */
export const CANCELLED_BY_CHOICES: { value: AssignmentCancelledByConstants; label: string }[] = [
  { value: AssignmentCancelledByConstants.Clinician, label: 'Clinician' },
  { value: AssignmentCancelledByConstants.Facility, label: 'Facility' },
  { value: AssignmentCancelledByConstants.Agency, label: 'Agency' },
];

/**
 * "End early" (a started assignment: the last day worked and a required reason) and "Cancel" (one that has not started: an optional reason), Chunk 54a. Both close the assignment: afterwards it
 * is read-only. The wording says so before the person confirms. Chunk 67a: both also ask "Who called it off?" (clinician, facility or agency) and for a reason from the tenant's cancellation-reason
 * list, both required; picking a reason pre-selects that reason's usual party when nobody has been chosen yet. The free-text box stays for the details.
 */
@Component({
  selector: 'app-end-assignment-dialog',
  standalone: true,
  imports: [ReactiveFormsModule, ModalComponent, FormFieldComponent, ButtonComponent],
  template: `
    <app-modal [title]="mode === 'end-early' ? 'End assignment early' : 'Cancel assignment'" [subtitle]="assignment.candidateName + ' · ' + assignment.jobTitle" size="sm" (closed)="closed.emit()">
      <form [formGroup]="form" (ngSubmit)="submit()" data-testid="end-form">
        @if (mode === 'end-early') {
          <p class="end__note">Planned to end {{ assignment.endDate }}. Ending it early cannot be undone.</p>
          <app-form-field label="Last day worked" [error]="lastDayError()">
            <input type="date" formControlName="lastDay" [min]="assignment.startDate" [max]="maxLastDay" aria-label="Last day worked" data-testid="end-last-day" />
          </app-form-field>
        } @else {
          <p class="end__note">This assignment has not started. Cancelling it cannot be undone.</p>
        }

        <fieldset class="end__who" [attr.aria-describedby]="whoError() ? 'end-who-error' : null" data-testid="end-who">
          <legend>Who called it off?</legend>
          <div class="end__radios">
            @for (choice of choices; track choice.value) {
              <label class="end__radio">
                <input type="radio" formControlName="cancelledBy" [value]="choice.value" [attr.data-testid]="'end-who-' + choice.value" />
                <span>{{ choice.label }}</span>
              </label>
            }
          </div>
          @if (whoError(); as message) {
            <p class="end__field-error" id="end-who-error" role="alert" data-testid="end-who-error">{{ message }}</p>
          }
        </fieldset>

        <app-form-field label="Reason" [error]="reasonIdError()">
          <select formControlName="cancellationReasonId" (change)="onReasonPicked()" aria-label="Reason it was called off" data-testid="end-reason-select">
            <option value="">{{ reasonsLoading() ? 'Loading reasons…' : 'Choose a reason' }}</option>
            @for (r of reasons(); track r.id) {
              <option [value]="r.id">{{ r.name }}</option>
            }
          </select>
        </app-form-field>

        @if (mode === 'end-early') {
          <app-form-field label="Details" [error]="reasonError()">
            <textarea formControlName="reason" rows="3" maxlength="500" aria-label="Reason for ending early" data-testid="end-reason"></textarea>
          </app-form-field>
        } @else {
          <app-form-field label="Details (optional)">
            <textarea formControlName="reason" rows="3" maxlength="500" aria-label="Reason for cancelling" data-testid="end-reason"></textarea>
          </app-form-field>
        }
        @if (error()) {
          <p class="end__error" role="alert" data-testid="end-error">{{ error() }}</p>
        }
        <div class="modal-actions">
          <app-button type="button" variant="ghost" (clicked)="closed.emit()">Keep assignment</app-button>
          <app-button type="submit" variant="danger" [disabled]="saving()">
            {{ saving() ? 'Saving…' : mode === 'end-early' ? 'End assignment' : 'Cancel assignment' }}
          </app-button>
        </div>
      </form>
    </app-modal>
  `,
  styles: [
    `
      .end__note {
        margin: 0 0 var(--space-3, 0.75rem);
        color: var(--color-text-muted, #5b6472);
      }
      .end__who {
        margin: 0 0 var(--space-3, 0.75rem);
        padding: 0;
        border: 0;
      }
      .end__who legend {
        padding: 0;
        margin-bottom: 0.35rem;
        font-weight: 600;
        font-size: 0.9rem;
      }
      .end__radios {
        display: flex;
        flex-wrap: wrap;
        gap: 0.5rem 1.25rem;
      }
      .end__radio {
        display: inline-flex;
        align-items: center;
        gap: 0.4rem;
      }
      .end__field-error {
        margin: 0.35rem 0 0;
        color: var(--color-danger, #b42318);
        font-size: 0.85rem;
      }
      .end__error {
        margin: 0 0 var(--space-3, 0.75rem);
        color: var(--color-danger, #b42318);
      }
    `,
  ],
})
export class EndAssignmentDialogComponent implements OnInit {
  @Input({ required: true }) assignment!: AssignmentModel;
  @Input() mode: EndAssignmentMode = 'end-early';
  @Output() finished = new EventEmitter<AssignmentModel>();
  @Output() closed = new EventEmitter<void>();

  private readonly fb = inject(FormBuilder);
  private readonly service = inject(AssignmentService);
  private readonly toast = inject(ToastService);
  private readonly reasonApi = inject(AssignmentCancellationReasonService);

  readonly choices = CANCELLED_BY_CHOICES;
  readonly reasons = signal<AssignmentCancellationReasonModel[]>([]);
  readonly reasonsLoading = signal(true);

  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly submitted = signal(false);

  readonly form = this.fb.nonNullable.group({
    lastDay: [''],
    reason: ['', Validators.maxLength(500)],
    cancelledBy: ['' as AssignmentCancelledByConstants | ''],
    cancellationReasonId: [''],
  });

  maxLastDay = '';

  ngOnInit(): void {
    this.maxLastDay = addDays(this.assignment.endDate, -1);
    if (this.mode === 'end-early') {
      this.form.patchValue({ lastDay: this.maxLastDay });
    }
    this.reasonApi.apiV1AssignmentCancellationReasonsGet({}).subscribe({
      next: (res) => {
        this.reasons.set([...res.items].sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name)));
        this.reasonsLoading.set(false);
      },
      error: (err) => {
        this.reasonsLoading.set(false);
        this.error.set(extractServerErrorMessage(err, "Couldn't load the reasons. Close this and try again."));
      },
    });
  }

  /** Picking a reason pre-selects its usual party, but only while nobody has been chosen: a choice already made is never overwritten. */
  onReasonPicked(): void {
    if (this.form.controls.cancelledBy.value) return;
    const reason = this.reasons().find((r) => r.id === this.form.controls.cancellationReasonId.value);
    if (reason?.defaultCancelledBy) this.form.controls.cancelledBy.setValue(reason.defaultCancelledBy);
  }

  whoError(): string | null {
    return this.submitted() && !this.form.controls.cancelledBy.value ? 'Say who called it off.' : null;
  }

  reasonIdError(): string | null {
    return this.submitted() && !this.form.controls.cancellationReasonId.value ? 'Pick a reason.' : null;
  }

  lastDayError(): string | null {
    if (!this.submitted() || this.mode !== 'end-early') return null;
    const value = this.form.controls.lastDay.value;
    if (!value) return 'Choose the last day worked.';
    return validLastDay(this.assignment, value) ? null : `The last day must be between ${this.assignment.startDate} and ${this.maxLastDay}.`;
  }

  reasonError(): string | null {
    if (!this.submitted() || this.mode !== 'end-early') return null;
    return this.form.controls.reason.value.trim().length >= 3 ? null : 'Give a reason of at least 3 characters.';
  }

  submit(): void {
    this.submitted.set(true);
    if (this.saving() || this.lastDayError() || this.reasonError() || this.whoError() || this.reasonIdError() || this.form.invalid) return;
    this.saving.set(true);
    this.error.set(null);
    const { lastDay, reason, cancelledBy, cancellationReasonId } = this.form.getRawValue();
    const who = cancelledBy as AssignmentCancelledByConstants;
    const request =
      this.mode === 'end-early'
        ? this.service.endEarly(this.assignment.ticketId, { lastDay, reason: reason.trim(), cancelledBy: who, cancellationReasonId })
        : this.service.cancel(this.assignment.ticketId, { reason: reason.trim() || null, cancelledBy: who, cancellationReasonId });
    request.subscribe({
      next: (updated) => {
        this.saving.set(false);
        this.toast.success(this.mode === 'end-early' ? `Assignment ended on ${updated.endDate} (planned ${updated.plannedEndDate ?? this.assignment.endDate}).` : 'Assignment cancelled.');
        this.finished.emit(updated);
      },
      error: (err) => {
        this.saving.set(false);
        this.error.set(extractServerErrorMessage(err, this.mode === 'end-early' ? "Couldn't end the assignment." : "Couldn't cancel the assignment."));
      },
    });
  }
}
