import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { ApiConfiguration } from '../../api/api-configuration';
import { StaffActionStateConstants } from '../../api/models/staff-action-state-constants';
import { ButtonComponent } from '../../shared/components/button/button';
import { CardComponent } from '../../shared/components/card/card';

interface StaffPasswordLink {
  state: StaffActionStateConstants;
  firstName?: string | null;
}

interface StaffPasswordResult {
  succeeded: boolean;
  state: StaffActionStateConstants;
  email?: string | null;
}

/**
 * Landing page of an emailed "choose your password" link (`.../set-password/{tenant}#token=...`), sent when an
 * integration (M20) created the person's account or when they ask for a reset. The token is read from the URL
 * fragment and removed from the address bar at once. Opening the page only asks the API whether the link can be
 * used (a read-only POST); the password is saved only when the person submits the form.
 *
 * Calls the anonymous `staff-password` endpoints through HttpClient directly (they are not in the generated client
 * until `npm run generate` is run against the new swagger.json).
 */
@Component({
  selector: 'app-set-password',
  standalone: true,
  imports: [RouterLink, ButtonComponent, CardComponent],
  templateUrl: './set-password.html',
  styleUrl: './set-password.scss',
})
export class SetPasswordComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly http = inject(HttpClient);
  private readonly config = inject(ApiConfiguration);

  readonly State = StaffActionStateConstants;
  readonly tenantSlug = this.route.snapshot.paramMap.get('tenantSlug')!;

  /** Kept out of the template and out of any signal. */
  private token: string | null;

  readonly loading = signal(true);
  readonly link = signal<StaffPasswordLink | null>(null);
  readonly done = signal<StaffPasswordResult | null>(null);
  readonly saving = signal(false);
  readonly password = signal('');
  readonly confirm = signal('');
  readonly errorMessage = signal<string | null>(null);

  constructor() {
    const params = new URLSearchParams(this.route.snapshot.fragment ?? '');
    this.token = params.get('token') || null;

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
      this.link.set({ state: StaffActionStateConstants.Invalid });
      return;
    }
    this.http.post<StaffPasswordLink>(this.url('resolve'), { token: this.token }).subscribe({
      next: (l) => {
        this.link.set(l);
        this.loading.set(false);
      },
      error: (e: HttpErrorResponse) => {
        this.loading.set(false);
        this.errorMessage.set(this.messageFor(e));
      },
    });
  }

  get mismatch(): boolean {
    return this.confirm().length > 0 && this.password() !== this.confirm();
  }

  get canSubmit(): boolean {
    return !this.saving() && this.password().length > 0 && this.password() === this.confirm();
  }

  onPassword(event: Event): void {
    this.password.set((event.target as HTMLInputElement).value);
  }

  onConfirm(event: Event): void {
    this.confirm.set((event.target as HTMLInputElement).value);
  }

  submit(): void {
    if (!this.canSubmit || !this.token) {
      return;
    }
    this.saving.set(true);
    this.errorMessage.set(null);
    this.http
      .post<StaffPasswordResult>(this.url('set'), { token: this.token, password: this.password() })
      .subscribe({
        next: (r) => {
          this.saving.set(false);
          if (r.succeeded || r.state !== StaffActionStateConstants.Valid) {
            // The link is spent (or was refused for good): never offer it again.
            this.token = null;
            this.password.set('');
            this.confirm.set('');
          }
          this.done.set(r);
        },
        error: (e: HttpErrorResponse) => {
          this.saving.set(false);
          this.errorMessage.set(this.messageFor(e));
        },
      });
  }

  private url(action: 'resolve' | 'set'): string {
    return `${this.config.rootUrl}/api/v1/public/${encodeURIComponent(this.tenantSlug)}/staff-password/${action}`;
  }

  private messageFor(e: HttpErrorResponse): string {
    if (e.status === 429) {
      return 'Too many attempts. Please wait a minute and try again.';
    }
    if (e.status === 404) {
      return 'This link does not belong to a HireHub workspace.';
    }
    if (e.status === 422) {
      const detail = (e.error as { detail?: string; title?: string } | null)?.detail;
      return detail || 'That password is not accepted. Please choose a longer, less common one.';
    }
    return 'Something went wrong. Please try again.';
  }
}
