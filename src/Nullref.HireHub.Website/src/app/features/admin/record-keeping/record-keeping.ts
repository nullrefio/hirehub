import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { catchError, finalize, of } from 'rxjs';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { SkeletonListComponent } from '../../../shared/components/skeleton/skeleton-list';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { ToastService } from '../../../shared/notifications/toast.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { AuthService } from '../../../core/auth/auth.service';
import { Permission } from '../../../core/auth/auth.models';
import { LegalHoldScopeConstants } from '../../../api/models/legal-hold-scope-constants';
import { RecordClassConstants } from '../../../api/models/record-class-constants';
import { LegalHold, OpenHoldPayload, RetentionPolicy, SetRetentionPolicyPayload } from '../../../shared/models/record-keeping';
import { RecordKeepingService } from '../../../shared/services/record-keeping.service';
import { TicketLookupService } from '../../../shared/services/ticket-lookup.service';
import { HintComponent } from '../../../shared/components/hint/hint';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/** RecordClassConstants ships exactly one member this chunk -- see shared/models/record-keeping.ts's
 * own top doc comment. Every call this page makes against the retention-policy endpoints
 * hardcodes this constant rather than offering a record-class picker. */
const RECORD_CLASS = RecordClassConstants.TicketApplicationRecord;

/**
 * Admin screen for legal holds and retention policy (TIER0-CHUNK21-SPEC.md §10,
 * Website/AGENTS.md's Chunk 21 design notes). Two independent `app-card` panels, following
 * features/jobs/job-scorecard/job-scorecard.ts's own precedent of stacking unrelated sections
 * on one page rather than tabbing them -- a RetentionPolicy panel and a LegalHold panel share no
 * state and load independently, so a failure in one never blocks the other.
 *
 * This route sits under the existing `/admin` OR-permission-gated route (app.routes.ts), the
 * same coarse gate every admin sub-page shares; write actions inside each panel are additionally
 * gated client-side on `auth.hasPermission(Permission.ManageRecordRetention)`, the same two-layer
 * pattern established by features/jobs/job-scorecard/job-scorecard.ts's own kickoff panel and
 * every other admin screen in this app -- the server's own per-action [HasPermission] is the
 * real gate.
 *
 * Deliberately NOT the home of the "comparable positions" compliance tool -- see
 * features/record-keeping/comparable-positions/comparable-positions.ts's own doc comment for why
 * that lives at its own top-level route instead of a tab here.
 */
@Component({
  selector: 'app-record-keeping',
  standalone: true,
  imports: [PageHelpComponent, ReactiveFormsModule, DatePipe, ButtonComponent, CardComponent, FormFieldComponent, SkeletonComponent, SkeletonListComponent, SkeletonTableComponent, HintComponent],
  templateUrl: './record-keeping.html',
  styleUrl: './record-keeping.scss',
})
export class RecordKeepingComponent {
  private readonly fb = inject(FormBuilder);
  private readonly recordKeepingService = inject(RecordKeepingService);
  private readonly toastService = inject(ToastService);
  private readonly lookup = inject(TicketLookupService);

  readonly auth = inject(AuthService);
  readonly Permission = Permission;
  readonly LegalHoldScopeConstants = LegalHoldScopeConstants;
  readonly holdScopes = Object.values(LegalHoldScopeConstants);

  // --- Retention policy panel ---

  readonly currentPolicy = signal<RetentionPolicy | null>(null);
  readonly policyLoading = signal(true);
  readonly policyLoadError = signal(false);

  readonly policyHistory = signal<RetentionPolicy[]>([]);
  readonly historyLoading = signal(true);
  readonly historyLoadError = signal(false);

  /** Sorted newest-first by ValidFrom, defensively -- RecordKeepingService.GetRetentionPolicyHistory
   * already orders this way server-side, but this is cheap insurance against relying on an
   * unconfirmed ordering contract. */
  readonly sortedPolicyHistory = computed(() =>
    [...this.policyHistory()].sort(
      (a, b) => new Date(b.validFrom).getTime() - new Date(a.validFrom).getTime(),
    ),
  );

  readonly policyForm = this.fb.nonNullable.group({
    durationDays: [365, [Validators.required, Validators.min(1)]],
    basis: ['', Validators.required],
    jurisdiction: [''],
  });

  // --- Legal hold panel ---

  readonly holds = signal<LegalHold[]>([]);
  readonly holdsLoading = signal(true);
  readonly holdsLoadError = signal(false);
  readonly showHoldForm = signal(false);

  readonly holdForm = this.fb.nonNullable.group({
    scope: [LegalHoldScopeConstants.Ticket, Validators.required],
    scopeId: ['', Validators.required],
    matterRef: ['', Validators.required],
  });

  /** Open holds first, then closed -- within each group, newest OpenedAt first.
   * RecordKeepingService.ListHolds already orders every hold by OpenedAt descending, so
   * filtering into two groups without re-sorting preserves that ordering within each group. */
  readonly sortedHolds = computed(() => {
    const all = this.holds();
    return [...all.filter((h) => !h.closedAt), ...all.filter((h) => !!h.closedAt)];
  });

  /** True while this form's request is in flight; blocks double submit. */
  readonly savingPolicy = signal(false);
  /** True while this form's request is in flight; blocks double submit. */
  readonly savingHold = signal(false);

  constructor() {
    this.loadCurrentPolicy();
    this.loadHistory();
    this.loadHolds();
    this.lookup.ensureLoaded().subscribe();
  }

  // --- Retention policy: loading ---

  private loadCurrentPolicy(): void {
    this.policyLoading.set(true);
    this.policyLoadError.set(false);
    this.recordKeepingService
      .getCurrentRetentionPolicy(RECORD_CLASS)
      .pipe(
        catchError(() => {
          this.policyLoadError.set(true);
          return of(null);
        }),
      )
      .subscribe((policy) => {
        this.currentPolicy.set(policy);
        this.policyLoading.set(false);
      });
  }

  private loadHistory(): void {
    this.historyLoading.set(true);
    this.historyLoadError.set(false);
    this.recordKeepingService
      .getRetentionPolicyHistory(RECORD_CLASS)
      .pipe(
        catchError(() => {
          this.historyLoadError.set(true);
          return of<RetentionPolicy[]>([]);
        }),
      )
      .subscribe((history) => {
        this.policyHistory.set(history);
        this.historyLoading.set(false);
      });
  }

  // --- Retention policy: form ---

  submitPolicy(): void {
    if (this.policyForm.invalid) {
      this.policyForm.markAllAsTouched();
      return;
    }

    if (this.savingPolicy()) {
      return;
    }
    this.savingPolicy.set(true);

    const raw = this.policyForm.getRawValue();
    const payload: SetRetentionPolicyPayload = {
      recordClass: RECORD_CLASS,
      durationDays: raw.durationDays,
      basis: raw.basis,
      jurisdiction: raw.jurisdiction === '' ? null : raw.jurisdiction,
    };

    this.recordKeepingService.setRetentionPolicy(payload).pipe(finalize(() => this.savingPolicy.set(false))).subscribe({
      next: () => {
        this.toastService.success('Retention policy replaced.');
        this.policyForm.reset({ durationDays: 365, basis: '', jurisdiction: '' });
        this.loadCurrentPolicy();
        this.loadHistory();
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't set the retention policy. Please try again."),
        ),
    });
  }

  // --- Legal holds: loading ---

  private loadHolds(): void {
    this.holdsLoading.set(true);
    this.holdsLoadError.set(false);
    this.recordKeepingService
      .listHolds()
      .pipe(
        catchError(() => {
          this.holdsLoadError.set(true);
          return of<LegalHold[]>([]);
        }),
      )
      .subscribe((holds) => {
        this.holds.set(holds);
        this.holdsLoading.set(false);
      });
  }

  // --- Legal holds: form + actions ---

  toggleHoldForm(): void {
    if (this.showHoldForm()) {
      this.showHoldForm.set(false);
      return;
    }
    this.holdForm.reset({
      scope: LegalHoldScopeConstants.Ticket,
      scopeId: '',
      matterRef: '',
    });
    this.showHoldForm.set(true);
  }

  /** Label text for the scope-id field, adjusted to the selected scope -- see
   * Website/AGENTS.md's Chunk 21 design notes: there is no ticket/job picker widget in this
   * codebase for arbitrary cross-entity id entry, so this is a raw id input labeled clearly
   * instead. */
  scopeIdLabel(): string {
    return this.holdForm.getRawValue().scope === LegalHoldScopeConstants.Job
      ? 'Job ID'
      : 'Ticket ID';
  }

  submitHold(): void {
    if (this.holdForm.invalid) {
      this.holdForm.markAllAsTouched();
      return;
    }

    if (this.savingHold()) {
      return;
    }
    this.savingHold.set(true);

    const raw = this.holdForm.getRawValue();
    const payload: OpenHoldPayload = {
      scope: raw.scope,
      scopeId: raw.scopeId,
      matterRef: raw.matterRef,
    };

    this.recordKeepingService.openHold(payload).pipe(finalize(() => this.savingHold.set(false))).subscribe({
      next: () => {
        this.toastService.success('Legal hold opened.');
        this.showHoldForm.set(false);
        this.loadHolds();
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't open the legal hold. Please try again."),
        ),
    });
  }

  closeHold(hold: LegalHold): void {
    this.recordKeepingService.closeHold(hold.id).subscribe({
      next: () => {
        this.toastService.success('Legal hold closed.');
        this.loadHolds();
      },
      error: (err) =>
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't close the legal hold. Please try again."),
        ),
    });
  }

  // --- Display helpers ---

  userDisplayName(userId: string | null | undefined): string {
    if (!userId) {
      return '—';
    }
    return this.lookup.userName(userId) ?? userId;
  }
}
