import { Component, EventEmitter, Input, OnInit, Output, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ClientContactModel } from '../../api/models/client-contact-model';
import { ClientContactRoleConstants } from '../../api/models/client-contact-role-constants';
import { FacilityModel } from '../../api/models/facility-model';
import { ButtonComponent } from '../../shared/components/button/button';
import { FormFieldComponent } from '../../shared/components/form-field/form-field';
import { ModalComponent } from '../../shared/components/modal/modal';
import { ToastService } from '../../shared/notifications/toast.service';
import { ClientService } from '../../shared/services/client.service';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { CONTACT_ROLES } from './client-labels';

/** Adds a business contact to a client or edits one (Chunk 57a). Contacts are the client's people (hiring manager, credentialing, billing...), never candidates: they do not appear in candidate search or counts. */
@Component({
  selector: 'app-contact-form-dialog',
  standalone: true,
  imports: [ReactiveFormsModule, ModalComponent, FormFieldComponent, ButtonComponent],
  template: `
    <app-modal [title]="contact ? 'Edit contact' : 'New contact'" size="md" (closed)="closed.emit()">
      <form [formGroup]="form" (ngSubmit)="submit()" data-testid="contact-form">
        <div class="contact-form__row">
          <app-form-field label="First name" [error]="nameError('firstName')">
            <input type="text" formControlName="firstName" maxlength="100" aria-label="First name" data-testid="contact-first" />
          </app-form-field>
          <app-form-field label="Last name" [error]="nameError('lastName')">
            <input type="text" formControlName="lastName" maxlength="100" aria-label="Last name" />
          </app-form-field>
        </div>
        <app-form-field label="Role">
          <select formControlName="role" aria-label="Role">
            @for (r of roles; track r.value) {
              <option [value]="r.value">{{ r.label }}</option>
            }
          </select>
        </app-form-field>
        <app-form-field label="Title">
          <input type="text" formControlName="title" maxlength="150" aria-label="Title" />
        </app-form-field>
        <app-form-field label="Facility" hint="Leave blank for someone who works across the whole client.">
          <select formControlName="facilityId" aria-label="Facility">
            <option value="">Whole client</option>
            @for (f of facilities; track f.id) {
              <option [value]="f.id">{{ f.name }}</option>
            }
          </select>
        </app-form-field>
        <app-form-field label="E-mail">
          <input type="email" formControlName="email" maxlength="254" aria-label="E-mail" />
        </app-form-field>
        <app-form-field label="Phone">
          <input type="text" formControlName="phone" maxlength="50" aria-label="Phone" />
        </app-form-field>
        <app-form-field label="Notes">
          <textarea rows="2" formControlName="notes" maxlength="1000" aria-label="Notes"></textarea>
        </app-form-field>
        <label class="contact-form__check">
          <input type="checkbox" formControlName="isPrimary" />
          Primary contact (the one to call first for this facility, or for the whole client; it replaces the previous primary there)
        </label>
        @if (contact) {
          <label class="contact-form__check">
            <input type="checkbox" formControlName="isActive" />
            Active (clear this when they leave the client)
          </label>
        }
        @if (error()) {
          <p class="contact-form__error" role="alert" data-testid="contact-form-error">{{ error() }}</p>
        }
        <div class="modal-actions">
          <app-button type="button" variant="ghost" (clicked)="closed.emit()">Cancel</app-button>
          <app-button type="submit" [disabled]="saving()">{{ saving() ? 'Saving…' : contact ? 'Save changes' : 'Add contact' }}</app-button>
        </div>
      </form>
    </app-modal>
  `,
  styles: [
    `
      .contact-form__row {
        display: grid;
        grid-template-columns: 1fr 1fr;
        gap: 0.75rem;
      }
      .contact-form__check {
        display: flex;
        gap: 0.5rem;
        align-items: center;
        margin: 0 0 var(--space-3, 0.75rem);
      }
      .contact-form__error {
        margin: 0 0 var(--space-3, 0.75rem);
        color: var(--color-danger, #b42318);
      }
    `,
  ],
})
export class ContactFormDialogComponent implements OnInit {
  @Input({ required: true }) clientId!: string;
  /** The client's facilities, for the optional "works at" pick. */
  @Input() facilities: FacilityModel[] = [];
  /** Set to edit; leave out to add. */
  @Input() contact: ClientContactModel | null = null;
  @Output() saved = new EventEmitter<ClientContactModel>();
  @Output() closed = new EventEmitter<void>();

  private readonly fb = inject(FormBuilder);
  private readonly service = inject(ClientService);
  private readonly toast = inject(ToastService);

  readonly roles = CONTACT_ROLES;
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly submitted = signal(false);

  readonly form = this.fb.nonNullable.group({
    firstName: ['', Validators.required],
    lastName: ['', Validators.required],
    role: [ClientContactRoleConstants.HiringManager as ClientContactRoleConstants],
    title: [''],
    facilityId: [''],
    email: [''],
    phone: [''],
    notes: [''],
    isPrimary: [false],
    isActive: [true],
  });

  ngOnInit(): void {
    const c = this.contact;
    if (c) {
      this.form.patchValue({
        firstName: c.firstName,
        lastName: c.lastName,
        role: c.role,
        title: c.title ?? '',
        facilityId: c.facilityId ?? '',
        email: c.email ?? '',
        phone: c.phone ?? '',
        notes: c.notes ?? '',
        isPrimary: c.isPrimary,
        isActive: c.isActive,
      });
    }
  }

  nameError(field: 'firstName' | 'lastName'): string | null {
    return this.submitted() && !this.form.controls[field].value.trim() ? (field === 'firstName' ? 'Enter the first name.' : 'Enter the last name.') : null;
  }

  submit(): void {
    this.submitted.set(true);
    if (this.saving() || this.nameError('firstName') || this.nameError('lastName')) return;
    this.saving.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    const model = {
      firstName: v.firstName.trim(),
      lastName: v.lastName.trim(),
      role: v.role,
      title: v.title.trim() || null,
      facilityId: v.facilityId || null,
      email: v.email.trim() || null,
      phone: v.phone.trim() || null,
      notes: v.notes.trim() || null,
      isPrimary: v.isPrimary,
      isActive: v.isActive,
    };
    const request = this.contact ? this.service.updateContact(this.clientId, this.contact.id, model) : this.service.createContact(this.clientId, model);
    request.subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.toast.success(this.contact ? 'Contact updated.' : 'Contact added.');
        this.saved.emit(saved);
      },
      error: (err) => {
        this.saving.set(false);
        this.error.set(extractServerErrorMessage(err, "Couldn't save the contact."));
      },
    });
  }
}
