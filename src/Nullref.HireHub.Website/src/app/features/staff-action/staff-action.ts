import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { StaffActionDecisionConstants } from '../../api/models/staff-action-decision-constants';
import { StaffActionPurposeConstants } from '../../api/models/staff-action-purpose-constants';
import { StaffActionResultModel } from '../../api/models/staff-action-result-model';
import { StaffActionStateConstants } from '../../api/models/staff-action-state-constants';
import { StaffActionSummaryModel } from '../../api/models/staff-action-summary-model';
import { PublicStaffActionService } from '../../api/services/public-staff-action.service';
import { ButtonComponent } from '../../shared/components/button/button';
import { CardComponent } from '../../shared/components/card/card';

/**
 * Landing page of an emailed staff action link (`.../act/{tenant}#token=...&decision=...`).
 * The token is read from the URL fragment and removed from the address bar at once. On load the
 * page only asks the API to describe the action (a read-only POST); the state changing call is
 * made only when the person presses a button, so an email scanner opening the link changes nothing.
 */
@Component({
  selector: 'app-staff-action',
  standalone: true,
  imports: [RouterLink, ButtonComponent, CardComponent],
  templateUrl: './staff-action.html',
  styleUrl: './staff-action.scss',
})
export class StaffActionComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(PublicStaffActionService);

  readonly Decision = StaffActionDecisionConstants;
  readonly Purpose = StaffActionPurposeConstants;
  readonly State = StaffActionStateConstants;

  readonly tenantSlug = this.route.snapshot.paramMap.get('tenantSlug')!;

  /** Kept out of the template and out of any signal. */
  private token: string | null;

  /** Which button the email link pointed at; only used to highlight it. */
  readonly hintedDecision: StaffActionDecisionConstants | null;

  readonly loading = signal(true);
  readonly summary = signal<StaffActionSummaryModel | null>(null);
  readonly result = signal<StaffActionResultModel | null>(null);
  readonly executing = signal(false);
  readonly comment = signal('');
  readonly rejecting = signal(false);
  readonly errorMessage = signal<string | null>(null);

  constructor() {
    const params = new URLSearchParams(this.route.snapshot.fragment ?? '');
    this.token = params.get('token') || null;
    const hint = params.get('decision');
    this.hintedDecision =
      Object.values(StaffActionDecisionConstants).find((d) => d === hint) ?? null;

    if (this.route.snapshot.fragment !== null) {
      void this.router.navigate([], {
        relativeTo: this.route,
        fragment: undefined,
        queryParamsHandling: 'preserve',
        replaceUrl: true,
      });
    }

    if (!this.token) {
      this.loading.set(false);
      this.summary.set({
        state: StaffActionStateConstants.Invalid,
        allowedDecisions: [],
        compensationHidden: false,
      });
      return;
    }
    this.api
      .apiV1PublicTenantSlugStaffActionsResolvePost({
        tenantSlug: this.tenantSlug,
        body: { token: this.token },
      })
      .subscribe({
        next: (s) => {
          this.summary.set(s);
          this.loading.set(false);
        },
        error: (e: HttpErrorResponse) => {
          this.loading.set(false);
          this.errorMessage.set(this.messageFor(e));
        },
      });
  }

  can(decision: StaffActionDecisionConstants): boolean {
    return this.summary()?.allowedDecisions.includes(decision) ?? false;
  }

  onComment(event: Event): void {
    this.comment.set((event.target as HTMLTextAreaElement).value);
  }

  startReject(): void {
    this.rejecting.set(true);
  }

  cancelReject(): void {
    this.rejecting.set(false);
    this.comment.set('');
  }

  execute(decision: StaffActionDecisionConstants): void {
    if (this.executing() || !this.token || !this.can(decision)) {
      return;
    }
    this.executing.set(true);
    this.errorMessage.set(null);
    const comment =
      decision === StaffActionDecisionConstants.Reject ? this.comment().trim() || null : null;
    this.api
      .apiV1PublicTenantSlugStaffActionsExecutePost({
        tenantSlug: this.tenantSlug,
        body: { token: this.token, decision, comment },
      })
      .subscribe({
        next: (r) => {
          this.executing.set(false);
          if (r.succeeded || r.state !== StaffActionStateConstants.Valid) {
            // The link is spent (or was refused for good): never offer it again.
            this.token = null;
          }
          this.result.set(r);
        },
        error: (e: HttpErrorResponse) => {
          this.executing.set(false);
          this.errorMessage.set(this.messageFor(e));
        },
      });
  }

  private messageFor(e: HttpErrorResponse): string {
    if (e.status === 429) {
      return 'Too many attempts. Please wait a minute and open the link again.';
    }
    if (e.status === 404) {
      return 'This link does not belong to a HireHub workspace.';
    }
    return 'Something went wrong. Please try again, or open HireHub directly.';
  }
}
