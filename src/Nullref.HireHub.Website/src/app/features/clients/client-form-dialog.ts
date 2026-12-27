import { Component, EventEmitter, Input, OnInit, Output, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ClientKindConstants } from '../../api/models/client-kind-constants';
import { ClientModel } from '../../api/models/client-model';
import { ButtonComponent } from '../../shared/components/button/button';
import { FormFieldComponent } from '../../shared/components/form-field/form-field';
import { ModalComponent } from '../../shared/components/modal/modal';
import { ToastService } from '../../shared/notifications/toast.service';
import { ClientService } from '../../shared/services/client.service';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { CLIENT_KINDS } from './client-labels';

/** Creates or edits a client (Chunk 57a). A client is the account the agency sells to: a health system, hospital, clinic or MSP. Retire one by clearing "Active"; its jobs and placements keep it. */
@Component({
  selector: 'app-client-form-dialog',
  standalone: true,
  imports: [ReactiveFormsModule, ModalComponent, FormFieldComponent, ButtonComponent],
  template: `
    <app-modal [title]="client ? 'Edit client' : 'New client'" size="md" (closed)="closed.emit()">
      <form [formGroup]="form" (ngSubmit)="submit()" data-testid="client-form">
        <app-form-field label="Name" [error]="nameError()">
          <input type="text" formControlName="name" maxlength="200" aria-label="Client name" data-testid="client-name" />
        </app-form-field>
        <app-form-field label="Kind">
          <select formControlName="kind" aria-label="Client kind">
            @for (k of kinds; track k.value) {
              <option [value]="k.value">{{ k.label }}</option>
            }
          </select>
        </app-form-field>
        <app-form-field label="Website">
          <input type="text" formControlName="website" maxlength="300" aria-label="Website" />
        </app-form-field>
        <app-form-field label="Phone">
          <input type="text" formControlName="phone" maxlength="50" aria-label="Phone" />
        </app-form-field>
        <app-form-field label="Notes">
          <textarea rows="3" formControlName="notes" maxlength="2000" aria-label="Notes"></textarea>
        </app-form-field>
        @if (client) {
          <label class="client-form__active">
            <input type="checkbox" formControlName="isActive" />
            Active (clear this to retire the client; its jobs and placements keep it)
          </label>
        }
        @if (error()) {
          <p class="client-form__error" role="alert" data-testid="client-form-error">{{ error() }}</p>
        }
        <div class="modal-actions">
          <app-button type="button" variant="ghost" (clicked)="closed.emit()">Cancel</app-button>
          <app-button type="submit" [disabled]="saving()">{{ saving() ? 'Saving…' : client ? 'Save changes' : 'Create client' }}</app-button>
        </div>
      </form>
    </app-modal>
  `,
  styles: [
    `
      .client-form__active {
        display: flex;
        gap: 0.5rem;
        align-items: center;
        margin: 0 0 var(--space-3, 0.75rem);
      }
      .client-form__error {
        margin: 0 0 var(--space-3, 0.75rem);
        color: var(--color-danger, #b42318);
      }
    `,
  ],
})
export class ClientFormDialogComponent implements OnInit {
  /** Set to edit; leave out to create. */
  @Input() client: ClientModel | null = null;
  @Output() saved = new EventEmitter<ClientModel>();
  @Output() closed = new EventEmitter<void>();

  private readonly fb = inject(FormBuilder);
  private readonly service = inject(ClientService);
  private readonly toast = inject(ToastService);

  readonly kinds = CLIENT_KINDS;
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly submitted = signal(false);

  readonly form = this.fb.nonNullable.group({
    name: ['', Validators.required],
    kind: [ClientKindConstants.HealthSystem as ClientKindConstants],
    website: [''],
    phone: [''],
    notes: [''],
    isActive: [true],
  });

  ngOnInit(): void {
    const c = this.client;
    if (c) {
      this.form.patchValue({ name: c.name, kind: c.kind, website: c.website ?? '', phone: c.phone ?? '', notes: c.notes ?? '', isActive: c.isActive });
    }
  }

  nameError(): string | null {
    return this.submitted() && !this.form.controls.name.value.trim() ? 'Enter the client name.' : null;
  }

  submit(): void {
    this.submitted.set(true);
    if (this.saving() || this.nameError()) return;
    this.saving.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    const model = {
      name: v.name.trim(),
      kind: v.kind,
      website: v.website.trim() || null,
      phone: v.phone.trim() || null,
      notes: v.notes.trim() || null,
      isActive: v.isActive,
      // The external id belongs to the Integration API; an edit here keeps whatever it has.
      externalId: this.client?.externalId ?? null,
    };
    const request = this.client ? this.service.update(this.client.id, model) : this.service.create(model);
    request.subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.toast.success(this.client ? 'Client updated.' : 'Client created.');
        this.saved.emit(saved);
      },
      error: (err) => {
        this.saving.set(false);
        this.error.set(extractServerErrorMessage(err, "Couldn't save the client."));
      },
    });
  }
}
