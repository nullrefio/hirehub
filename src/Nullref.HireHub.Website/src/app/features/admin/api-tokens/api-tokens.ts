import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, finalize, of } from 'rxjs';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { HintComponent } from '../../../shared/components/hint/hint';
import { IconComponent } from '../../../shared/components/icon/icon';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { ApiTokenModel } from '../../../shared/models/api-token';
import { IntegrationClientModel } from '../../../shared/models/integration-client';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ApiTokenService } from '../../../shared/services/api-token.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { IntegrationClientService } from '../../../shared/services/integration-client.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/** Default lifetime shown in the create form (matches the server's own now + 365 days default). */
const DEFAULT_EXPIRY_DAYS = 365;

function pad(n: number): string {
  return n < 10 ? `0${n}` : `${n}`;
}

/** Local calendar date as `YYYY-MM-DD` (what an `<input type="date">` uses), `days` from now. */
export function localDateInput(days: number, from: Date = new Date()): string {
  const d = new Date(from.getFullYear(), from.getMonth(), from.getDate() + days);
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}

/**
 * Serialization of the chosen expiry date: the end of that calendar day in UTC, i.e.
 * `<date>T23:59:59Z`. The picked day is therefore always valid through its whole UTC day and
 * (with a minimum of "tomorrow") is always in the future for the server's check.
 */
export function expiryToIso(dateInput: string): string {
  return `${dateInput}T23:59:59Z`;
}

/** The date must be at least tomorrow (local calendar) when present. */
function minTomorrow(control: AbstractControl): ValidationErrors | null {
  const value = control.value as string;
  if (!value) return null;
  return value >= localDateInput(1) ? null : { minDate: true };
}

/**
 * Admin screen for machine-to-machine API tokens (ManageCompanySettings). Lists tokens, creates
 * them in a modal and reveals the plaintext secret exactly once in a second modal.
 *
 * Show-once rule: the plaintext lives ONLY in the `createdToken` signal. It is set from the
 * create response, cleared by `acknowledgeToken()` (close, Escape, or the primary button), and
 * is never copied to a service, storage, route state, the token list or a log. The list stores
 * only the `apiToken` metadata from the response.
 */
@Component({
  selector: 'app-api-tokens',
  standalone: true,
  imports: [
    PageHelpComponent,
    ReactiveFormsModule,
    RouterLink,
    DatePipe,
    IconComponent,
    ButtonComponent,
    FormFieldComponent,
    ModalComponent,
    SkeletonTableComponent,
    HintComponent,
  ],
  templateUrl: './api-tokens.html',
  styleUrl: './api-tokens.scss',
})
export class ApiTokensComponent {
  private readonly fb = inject(FormBuilder);
  private readonly apiTokenService = inject(ApiTokenService);
  private readonly toastService = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);
  private readonly clientService = inject(IntegrationClientService);

  readonly auth = inject(AuthService);
  readonly Permission = Permission;

  readonly tokens = signal<ApiTokenModel[]>([]);
  /** Every integration client; only the active ones can be chosen for a new token. */
  readonly clients = signal<IntegrationClientModel[]>([]);
  readonly activeClients = computed(() => this.clients().filter((c) => c.isActive));
  readonly loading = signal(true);
  readonly loadError = signal(false);
  readonly saving = signal(false);
  readonly showCreate = signal(false);

  /** The plaintext token, held only until the admin acknowledges the show-once modal. */
  readonly createdToken = signal<string | null>(null);
  readonly createdName = signal('');

  readonly canManage = computed(() => this.auth.hasPermission(Permission.ManageCompanySettings));
  /** Earliest selectable expiry date (tomorrow). */
  readonly minDate = localDateInput(1);

  readonly form = this.fb.nonNullable.group({
    name: ['', Validators.required],
    integrationClientId: ['', Validators.required],
    description: [''],
    neverExpires: [false],
    expiresOn: [localDateInput(DEFAULT_EXPIRY_DAYS), [Validators.required, minTomorrow]],
  });

  constructor() {
    this.form.controls.neverExpires.valueChanges.subscribe((never) => {
      if (never) {
        this.form.controls.expiresOn.disable();
      } else {
        this.form.controls.expiresOn.enable();
      }
    });
    this.load();
  }

  private load(): void {
    this.loading.set(true);
    this.loadError.set(false);
    this.apiTokenService
      .list()
      .pipe(
        catchError(() => {
          this.loadError.set(true);
          return of<ApiTokenModel[]>([]);
        }),
      )
      .subscribe((tokens) => {
        this.tokens.set(tokens);
        this.loading.set(false);
      });
    this.clientService
      .list()
      .pipe(catchError(() => of<IntegrationClientModel[]>([])))
      .subscribe((clients) => this.clients.set(clients));
  }

  fieldError(name: 'name' | 'expiresOn' | 'integrationClientId'): string | null {
    const c = this.form.controls[name];
    if (!c.touched || !c.errors) return null;
    if (c.errors['required']) {
      if (name === 'name') return 'Name is required.';
      return name === 'integrationClientId' ? 'Choose an integration client.' : 'Choose an expiry date.';
    }
    if (c.errors['minDate']) return 'The expiry date must be in the future.';
    return null;
  }

  startCreate(): void {
    if (!this.canManage()) return;
    this.form.reset({
      name: '',
      integrationClientId: '',
      description: '',
      neverExpires: false,
      expiresOn: localDateInput(DEFAULT_EXPIRY_DAYS),
    });
    this.form.controls.expiresOn.enable();
    this.showCreate.set(true);
  }

  cancelCreate(): void {
    this.showCreate.set(false);
  }

  create(): void {
    if (!this.canManage()) return;
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    if (this.saving()) return;
    this.saving.set(true);

    const raw = this.form.getRawValue();
    const description = raw.description.trim();
    this.apiTokenService
      .create({
        name: raw.name.trim(),
        integrationClientId: raw.integrationClientId,
        description: description === '' ? null : description,
        expiresAt: raw.neverExpires ? null : expiryToIso(raw.expiresOn),
        neverExpires: raw.neverExpires,
      })
      .pipe(finalize(() => this.saving.set(false)))
      .subscribe({
        next: (created) => {
          this.tokens.update((tokens) => [created.apiToken, ...tokens]);
          this.createdName.set(created.apiToken.name);
          this.createdToken.set(created.token);
          this.showCreate.set(false);
          this.toastService.success('API token created.');
        },
        error: (err) =>
          this.toastService.error(
            extractServerErrorMessage(err, "Couldn't create this API token. Please try again."),
          ),
      });
  }

  /** Copies the plaintext token; falls back to selecting it for a manual copy. */
  async copyToken(input?: HTMLInputElement): Promise<void> {
    const token = this.createdToken();
    if (token === null) return;
    try {
      if (!navigator.clipboard) {
        throw new Error('Clipboard unavailable');
      }
      await navigator.clipboard.writeText(token);
      this.toastService.success('Token copied');
    } catch {
      input?.select();
      this.toastService.error('Could not copy the token — select it and copy it manually.');
    }
  }

  /** Discards the plaintext token for good. */
  acknowledgeToken(): void {
    this.createdToken.set(null);
    this.createdName.set('');
  }

  async remove(token: ApiTokenModel): Promise<void> {
    if (!this.canManage()) return;
    const label = token.isExpired ? `expired API token "${token.name}"` : `API token "${token.name}"`;
    if (!(await this.confirmService.confirmDelete(label))) {
      return;
    }
    const previous = this.tokens();
    this.tokens.update((tokens) => tokens.filter((t) => t.id !== token.id));

    this.apiTokenService.delete(token.id).subscribe({
      next: () => this.toastService.success(`Deleted the API token "${token.name}".`),
      error: (err) => {
        this.tokens.set(previous);
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't delete this API token. Please try again."),
        );
      },
    });
  }
}
