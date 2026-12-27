import { Component, EventEmitter, Input, OnInit, Output, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { SubmittalModel } from '../../api/models/submittal-model';
import { SubmittalStatusConstants } from '../../api/models/submittal-status-constants';
import { ButtonComponent } from '../../shared/components/button/button';
import { FormFieldComponent } from '../../shared/components/form-field/form-field';
import { ModalComponent } from '../../shared/components/modal/modal';
import { ToastService } from '../../shared/notifications/toast.service';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { SubmittalService } from './submittal.service';
import { STATUS_OPTIONS, statusView } from './submittal-view';

/** "Record the client's answer" (Chunk 58a): the new status and an optional note. The server stamps the time of the answer. */
@Component({
  selector: 'app-submittal-status-dialog',
  standalone: true,
  imports: [ReactiveFormsModule, ModalComponent, FormFieldComponent, ButtonComponent],
  template: `
    <app-modal title="Client response" [subtitle]="subtitle" size="sm" (closed)="closed.emit()">
      <form [formGroup]="form" (ngSubmit)="submit()" data-testid="status-form">
        <app-form-field label="Status">
          <select formControlName="status" aria-label="Submittal status" data-testid="status-select">
            @for (s of options; track s) {
              <option [value]="s">{{ view(s).label }}</option>
            }
          </select>
        </app-form-field>
        <app-form-field label="Note (optional)" hint="What the client said.">
          <textarea formControlName="responseNote" rows="3" maxlength="1000" aria-label="Client response note" data-testid="status-note"></textarea>
        </app-form-field>
        @if (error()) {
          <p class="status__error" role="alert" data-testid="status-error">{{ error() }}</p>
        }
        <div class="modal-actions">
          <app-button type="button" variant="ghost" (clicked)="closed.emit()">Cancel</app-button>
          <app-button type="submit" [disabled]="saving()" data-testid="status-save">{{ saving() ? 'Saving…' : 'Save' }}</app-button>
        </div>
      </form>
    </app-modal>
  `,
  styles: [
    `
      .status__error {
        margin: 0 0 var(--space-3, 0.75rem);
        color: var(--color-danger, #b42318);
      }
    `,
  ],
})
export class SubmittalStatusDialogComponent implements OnInit {
  @Input({ required: true }) ticketId!: string;
  @Input({ required: true }) submittal!: SubmittalModel;
  @Output() saved = new EventEmitter<SubmittalModel>();
  @Output() closed = new EventEmitter<void>();

  private readonly fb = inject(FormBuilder);
  private readonly service = inject(SubmittalService);
  private readonly toast = inject(ToastService);

  readonly options = STATUS_OPTIONS;
  readonly view = statusView;
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    status: [SubmittalStatusConstants.Sent as SubmittalStatusConstants, Validators.required],
    responseNote: ['', Validators.maxLength(1000)],
  });

  get subtitle(): string {
    return this.submittal.contactName ? `Sent to ${this.submittal.contactName}` : 'Sent to the client';
  }

  ngOnInit(): void {
    this.form.patchValue({ status: this.submittal.status, responseNote: this.submittal.clientResponseNote ?? '' });
  }

  submit(): void {
    if (this.form.invalid || this.saving()) return;
    this.saving.set(true);
    this.error.set(null);
    const { status, responseNote } = this.form.getRawValue();
    this.service.updateStatus(this.ticketId, this.submittal.id, { status, responseNote: responseNote.trim() || null }).subscribe({
      next: (updated) => {
        this.saving.set(false);
        this.toast.success(`Marked ${statusView(updated.status).label.toLowerCase()}.`);
        this.saved.emit(updated);
      },
      error: (err) => {
        this.saving.set(false);
        this.error.set(extractServerErrorMessage(err, "Couldn't save the response."));
      },
    });
  }
}
