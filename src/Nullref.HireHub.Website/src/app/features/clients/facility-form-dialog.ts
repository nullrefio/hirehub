import { Component, EventEmitter, Input, OnInit, Output, computed, inject, signal } from '@angular/core';
import { catchError, of, switchMap } from 'rxjs';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ClientCredentialRequirementModel } from '../../api/models/client-credential-requirement-model';
import { CredentialTypeModel } from '../../api/models/credential-type-model';
import { FacilityModel } from '../../api/models/facility-model';
import { ButtonComponent } from '../../shared/components/button/button';
import {
  CredentialRequirementPickerComponent,
  RequirementChoices,
  applyRequirementChoice,
  requirementChoices,
  requirementInputs,
} from '../../shared/components/credential-requirement-picker/credential-requirement-picker';
import { FormFieldComponent } from '../../shared/components/form-field/form-field';
import { HintComponent } from '../../shared/components/hint/hint';
import { ModalComponent } from '../../shared/components/modal/modal';
import { ToastService } from '../../shared/notifications/toast.service';
import { ClientService } from '../../shared/services/client.service';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { JobCredentialRequirementService } from '../jobs/job-credential-requirement.service';

/** Adds a facility to a client or edits one (Chunk 57a). A facility is a site of a client: the hospital, clinic or unit a job is at. The name must be unique within the client. */
@Component({
  selector: 'app-facility-form-dialog',
  standalone: true,
  imports: [ReactiveFormsModule, ModalComponent, FormFieldComponent, ButtonComponent, HintComponent, CredentialRequirementPickerComponent],
  template: `
    <app-modal [title]="facility ? 'Edit facility' : 'New facility'" size="md" (closed)="closed.emit()">
      <form [formGroup]="form" (ngSubmit)="submit()" data-testid="facility-form">
        <app-form-field label="Name" [error]="nameError()">
          <input type="text" formControlName="name" maxlength="250" aria-label="Facility name" data-testid="facility-name" />
        </app-form-field>
        <app-form-field label="Address">
          <input type="text" formControlName="addressLine1" maxlength="200" aria-label="Address" />
        </app-form-field>
        <div class="facility-form__row">
          <app-form-field label="City">
            <input type="text" formControlName="city" maxlength="100" aria-label="City" />
          </app-form-field>
          <app-form-field label="State" hint="Two letters, for example TX.">
            <input type="text" formControlName="state" maxlength="2" aria-label="State" />
          </app-form-field>
          <app-form-field label="ZIP">
            <input type="text" formControlName="postalCode" maxlength="20" aria-label="ZIP" />
          </app-form-field>
        </div>
        @if (pointHint(); as hint) {
          <p class="facility-form__point" data-testid="facility-point-hint">{{ hint }}</p>
        }
        <app-form-field label="Phone">
          <input type="text" formControlName="phone" maxlength="50" aria-label="Phone" />
        </app-form-field>
        @if (facility) {
          <label class="facility-form__active">
            <input type="checkbox" formControlName="isActive" />
            Active (clear this to retire the facility; jobs and placements already there keep it)
          </label>
        }
        @if (types().length > 0) {
          <p class="facility-form__group-label">
            Required credentials
            <app-hint title="Facility requirements" guide="ins-readiness">What this facility asks for on top of the client's own list and each job's. <strong>Required</strong> ones count towards "n/m ready" for every job at this facility.</app-hint>
          </p>
          @if (clientWide().length > 0) {
            <p class="facility-form__inherited" data-testid="facility-inherited">Also asked by the client: {{ clientWideText() }}.</p>
          }
          <app-credential-requirement-picker [types]="types()" [value]="choices()" idPrefix="facility-req-" (changed)="choose($event.typeId, $event.value)" />
        }
        @if (error()) {
          <p class="facility-form__error" role="alert" data-testid="facility-form-error">{{ error() }}</p>
        }
        <div class="modal-actions">
          <app-button type="button" variant="ghost" (clicked)="closed.emit()">Cancel</app-button>
          <app-button type="submit" [disabled]="saving()">{{ saving() ? 'Saving…' : facility ? 'Save changes' : 'Add facility' }}</app-button>
        </div>
      </form>
    </app-modal>
  `,
  styles: [
    `
      .facility-form__row {
        display: grid;
        grid-template-columns: 2fr 1fr 1fr;
        gap: 0.75rem;
      }
      .facility-form__point {
        margin: 0 0 var(--space-3, 0.75rem);
        color: var(--color-text-muted);
        font-size: 0.875rem;
      }
      .facility-form__active {
        display: flex;
        gap: 0.5rem;
        align-items: center;
        margin: 0 0 var(--space-3, 0.75rem);
      }
      .facility-form__group-label {
        margin: 0 0 0.5rem;
        font-weight: 600;
      }
      .facility-form__inherited {
        margin: 0 0 0.5rem;
        color: var(--color-text-muted);
        font-size: 0.875rem;
      }
      .facility-form__error {
        margin: 0 0 var(--space-3, 0.75rem);
        color: var(--color-danger, #b42318);
      }
    `,
  ],
})
export class FacilityFormDialogComponent implements OnInit {
  @Input({ required: true }) clientId!: string;
  /** Set to edit; leave out to add. */
  @Input() facility: FacilityModel | null = null;
  @Output() saved = new EventEmitter<FacilityModel>();
  @Output() closed = new EventEmitter<void>();

  private readonly fb = inject(FormBuilder);
  private readonly service = inject(ClientService);
  private readonly toast = inject(ToastService);
  private readonly typeService = inject(JobCredentialRequirementService);

  /** Chunk 57c: the credential types to pick from, the picks for THIS facility (and what they were when loaded), and the client-wide rows shown for information. */
  readonly types = signal<CredentialTypeModel[]>([]);
  readonly choices = signal<RequirementChoices>({});
  private readonly original = signal<RequirementChoices>({});
  private requirementsLoaded = false;
  readonly clientWide = signal<ClientCredentialRequirementModel[]>([]);
  readonly clientWideText = computed(() => this.clientWide().map((r) => (r.isRequired ? r.typeName : `${r.typeName} (nice to have)`)).join(', '));

  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly submitted = signal(false);

  readonly form = this.fb.nonNullable.group({
    name: ['', Validators.required],
    addressLine1: [''],
    city: [''],
    state: [''],
    postalCode: [''],
    phone: [''],
    isActive: [true],
  });

  ngOnInit(): void {
    const f = this.facility;
    if (f) {
      this.form.patchValue({ name: f.name, addressLine1: f.addressLine1 ?? '', city: f.city ?? '', state: f.state ?? '', postalCode: f.postalCode ?? '', phone: f.phone ?? '', isActive: f.isActive });
    }
    // An unloadable catalog or list just hides the section; the facility itself still saves.
    this.typeService.types().pipe(catchError(() => of<CredentialTypeModel[]>([]))).subscribe((types) => this.types.set(types));
    // If the list cannot be read the picks stay unsaveable (`requirementsLoaded` stays false): replacing a set that was never read could wipe it.
    this.service.credentialRequirements(this.clientId).subscribe({
      next: (rows) => {
        this.clientWide.set(rows.filter((r) => !r.facilityId));
        const own = requirementChoices(rows.filter((r) => !!f && r.facilityId === f.id));
        this.choices.set(own);
        this.original.set(own);
        this.requirementsLoaded = true;
      },
      error: () => undefined,
    });
  }

  choose(typeId: string, value: string): void {
    this.choices.set(applyRequirementChoice(this.choices(), typeId, value));
  }

  /** Whether the picks differ from what was loaded. Never when the list failed to load: replacing a set that was never read could wipe it. */
  private requirementsChanged(): boolean {
    return this.requirementsLoaded && JSON.stringify(sortKeys(this.choices())) !== JSON.stringify(sortKeys(this.original()));
  }

  /** Chunk 68a: whether the saved ZIP gave the facility a map point. Only said while the ZIP box still shows the saved ZIP (the point is worked out on save). */
  pointHint(): string | null {
    const f = this.facility;
    const saved = f?.postalCode?.trim();
    if (!f || !saved || this.form.controls.postalCode.value.trim() !== saved) return null;
    return f.hasPoint ? 'Map point found' : 'No map point for this ZIP';
  }

  nameError(): string | null {
    return this.submitted() && !this.form.controls.name.value.trim() ? 'Enter the facility name.' : null;
  }

  submit(): void {
    this.submitted.set(true);
    if (this.saving() || this.nameError()) return;
    this.saving.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    const model = {
      name: v.name.trim(),
      addressLine1: v.addressLine1.trim() || null,
      city: v.city.trim() || null,
      state: v.state.trim().toUpperCase() || null,
      postalCode: v.postalCode.trim() || null,
      phone: v.phone.trim() || null,
      isActive: v.isActive,
      externalId: this.facility?.externalId ?? null,
    };
    const request = this.facility ? this.service.updateFacility(this.clientId, this.facility.id, model) : this.service.createFacility(this.clientId, model);
    const changed = this.requirementsChanged();
    request
      .pipe(
        switchMap((saved) =>
          changed
            ? this.service.replaceCredentialRequirements(this.clientId, saved.id, requirementInputs(this.choices())).pipe(
                switchMap(() => of(saved)),
                catchError((err: unknown) => {
                  // The facility is saved already: say so, and let the person reopen it to retry the requirements.
                  this.toast.error(extractServerErrorMessage(err, "The facility was saved, but its credential requirements weren't. Open the facility to try again."));
                  return of(saved);
                }),
              )
            : of(saved),
        ),
      )
      .subscribe({
        next: (saved) => {
          this.saving.set(false);
          this.toast.success(this.facility ? 'Facility updated.' : 'Facility added.');
          this.saved.emit(saved);
        },
        error: (err) => {
          this.saving.set(false);
          this.error.set(extractServerErrorMessage(err, "Couldn't save the facility."));
        },
      });
  }
}

function sortKeys(choices: RequirementChoices): [string, string][] {
  return Object.entries(choices).sort(([a], [b]) => a.localeCompare(b));
}
