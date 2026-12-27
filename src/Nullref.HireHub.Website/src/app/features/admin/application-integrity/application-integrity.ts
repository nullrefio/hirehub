import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { catchError, finalize, of } from 'rxjs';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { IconComponent } from '../../../shared/components/icon/icon';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { AuthService } from '../../../core/auth/auth.service';
import { Permission } from '../../../core/auth/auth.models';
import { SpamBlocklistEntryTypeConstants } from '../../../api/models/spam-blocklist-entry-type-constants';
import { SaveSpamBlocklistEntryPayload, SpamBlocklistEntry } from '../../../shared/models/spam-blocklist';
import { ApplicationIntegrityService } from '../../../shared/services/application-integrity.service';
import { TicketLookupService } from '../../../shared/services/ticket-lookup.service';
import { HintComponent } from '../../../shared/components/hint/hint';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/** Human-readable labels for SpamBlocklistEntryTypeConstants -- the generated TS enum only
 * carries the raw member names (Email/EmailDomain/IpAddress), not the backend's own
 * [Display(Name = ...)] text (SpamBlocklistEntryTypeConstants.cs), which is not reflected
 * anywhere in ng-openapi-gen's output. Confirmed against the real backend enum's [Display]
 * attributes before writing this map, not guessed. */
const TYPE_LABELS: Record<SpamBlocklistEntryTypeConstants, string> = {
  [SpamBlocklistEntryTypeConstants.Email]: 'Email address',
  [SpamBlocklistEntryTypeConstants.EmailDomain]: 'Email domain',
  [SpamBlocklistEntryTypeConstants.IpAddress]: 'IP address',
};

/** Hint text for the value field, per selected type -- mirrors the backend's own [Display]
 * Description text for each member (SpamBlocklistEntryTypeConstants.cs), plus an explicit
 * "no wildcards" reminder per this chunk's own design note (Website/AGENTS.md's Chunk 22
 * section): matching is always an exact, case-insensitive comparison server-side
 * (SpamBlocklistEntry matching logic, IApplicationIntegrityService), never a wildcard or regex,
 * so an entry like "*.spam.com" would not do what it looks like it should. */
const TYPE_VALUE_HINTS: Record<SpamBlocklistEntryTypeConstants, string> = {
  [SpamBlocklistEntryTypeConstants.Email]:
    'An exact, case-insensitive email address match, e.g. "spammer@example.com". No wildcards.',
  [SpamBlocklistEntryTypeConstants.EmailDomain]:
    'Everything after the @ in a submitted email address, case-insensitive, e.g. "example.com". No wildcards.',
  [SpamBlocklistEntryTypeConstants.IpAddress]:
    "An exact match against the submitting request's remote IP address. No wildcards or CIDR ranges.",
};

/** Shown inline near the value field on a 409 duplicate response (DuplicateSpamBlocklistEntryException).
 * Not the server's own exception message -- see ApplicationIntegrityService's own doc comment
 * for why (extractServerErrorMessage does not parse the `{ error: "..." }` body shape this
 * particular 409 actually returns), a fixed message following
 * features/tenant/create-tenant/create-tenant.ts's own "branch on err.status === 409, show a
 * fixed message" precedent instead. */
const DUPLICATE_ENTRY_MESSAGE = 'An entry for this type and value already exists.';

/**
 * Admin screen for the application-integrity spam blocklist (TIER0-CHUNK22-SPEC.md §10,
 * Website/AGENTS.md's Chunk 22 design notes) -- a flat list of SpamBlocklistEntry rows plus an
 * add form, backed by ApplicationIntegrityController's three routes. No nested sub-entities and
 * no history table, so this is structured like features/admin/outcome-reasons/outcome-reasons.ts
 * (a signal-based list, an inline form, optimistic local-list updates on add/delete) rather than
 * features/admin/record-keeping/record-keeping.ts's own multi-panel shape -- but it borrows that
 * file's `auth.hasPermission(Permission.ManageApplicationIntegrity)` component-level gate
 * (SpamBlocklistEntryModel has no field identifying which permission set the caller actually
 * holds within the 'admin' route's own OR-gate, so the write affordances below are hidden
 * client-side for a caller who only holds a different one of that route's several permissions;
 * the server's own per-action [HasPermission] is the real gate either way).
 *
 * SpamBlocklistEntryModel has no "added-when" (created timestamp) field despite the design
 * note's own mention of one -- see shared/models/spam-blocklist.ts's own doc comment; not shown
 * here since it is not on the wire model. `addedByUserId` is resolved to a display name via
 * TicketLookupService, the same pattern record-keeping.ts's own userDisplayName() already
 * establishes for this app.
 */
@Component({
  selector: 'app-application-integrity',
  standalone: true,
  imports: [PageHelpComponent, ReactiveFormsModule, IconComponent, ButtonComponent, CardComponent, FormFieldComponent, SkeletonTableComponent, HintComponent],
  templateUrl: './application-integrity.html',
  styleUrl: './application-integrity.scss',
})
export class ApplicationIntegrityComponent {
  private readonly fb = inject(FormBuilder);
  private readonly applicationIntegrityService = inject(ApplicationIntegrityService);
  private readonly toastService = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);
  private readonly lookup = inject(TicketLookupService);

  readonly auth = inject(AuthService);
  readonly Permission = Permission;
  readonly entryTypes = Object.values(SpamBlocklistEntryTypeConstants);

  readonly entries = signal<SpamBlocklistEntry[]>([]);
  readonly loading = signal(true);
  readonly loadError = signal(false);

  /** Set to DUPLICATE_ENTRY_MESSAGE on a 409 from the add form's submit(); shown inline near
   * the value field via app-form-field's own [error] input rather than a toast, per this
   * chunk's own design note. Cleared on every form edit and on every new submit attempt so a
   * stale message never lingers once the admin has changed something. */
  readonly duplicateError = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    type: [SpamBlocklistEntryTypeConstants.Email, Validators.required],
    value: ['', Validators.required],
    notes: [''],
  });

  /** True while this form's request is in flight; blocks double submit. */
  readonly saving = signal(false);

  constructor() {
    this.load();
    this.lookup.ensureLoaded().subscribe();
    this.form.valueChanges.subscribe(() => this.duplicateError.set(null));
  }

  private load(): void {
    this.loading.set(true);
    this.loadError.set(false);
    this.applicationIntegrityService
      .list()
      .pipe(
        catchError(() => {
          this.loadError.set(true);
          return of<SpamBlocklistEntry[]>([]);
        }),
      )
      .subscribe((entries) => {
        this.entries.set(entries);
        this.loading.set(false);
      });
  }

  typeLabel(type: SpamBlocklistEntryTypeConstants): string {
    return TYPE_LABELS[type];
  }

  valueHint(): string {
    return TYPE_VALUE_HINTS[this.form.getRawValue().type];
  }

  userDisplayName(userId: string): string {
    return this.lookup.userName(userId) ?? userId;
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

    this.duplicateError.set(null);
    const raw = this.form.getRawValue();
    const payload: SaveSpamBlocklistEntryPayload = {
      type: raw.type,
      value: raw.value,
      notes: raw.notes === '' ? null : raw.notes,
    };

    this.applicationIntegrityService.add(payload).pipe(finalize(() => this.saving.set(false))).subscribe({
      next: (created) => {
        this.entries.update((entries) => [...entries, created]);
        this.toastService.success('Blocklist entry added.');
        this.form.reset({ type: SpamBlocklistEntryTypeConstants.Email, value: '', notes: '' });
      },
      error: (err: HttpErrorResponse) => {
        if (err.status === 409) {
          this.duplicateError.set(DUPLICATE_ENTRY_MESSAGE);
          return;
        }
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't add this blocklist entry. Please try again."),
        );
      },
    });
  }

  async remove(entry: SpamBlocklistEntry): Promise<void> {
    if (!(await this.confirmService.confirmDelete(`blocklist entry "${entry.value}"`))) {
      return;
    }
    const previous = this.entries();
    this.entries.update((entries) => entries.filter((e) => e.id !== entry.id));

    this.applicationIntegrityService.remove(entry.id).subscribe({
      next: () => this.toastService.success(`Deleted the "${this.typeLabel(entry.type)}" entry "${entry.value}".`),
      error: (err) => {
        this.entries.set(previous);
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't delete this blocklist entry. Please try again."),
        );
      },
    });
  }
}
