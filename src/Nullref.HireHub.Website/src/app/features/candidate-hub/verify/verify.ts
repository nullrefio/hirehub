import { Component, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { PublicCandidateAuthService } from '../../../api/services/public-candidate-auth.service';
import { CandidateSessionService } from '../../../core/candidate/candidate-session.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';

/**
 * Landing page of the emailed link (`.../my/verify#token=...`). The token is read from the URL
 * fragment and removed from the address bar straight away. It is only sent to the API when the
 * candidate presses Continue, so an email scanner that merely opens the link cannot use up the
 * single-use token.
 */
@Component({
  selector: 'app-candidate-verify',
  standalone: true,
  imports: [RouterLink, ButtonComponent, CardComponent],
  templateUrl: './verify.html',
  styleUrl: './verify.scss',
})
export class CandidateVerifyComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly auth = inject(PublicCandidateAuthService);
  private readonly session = inject(CandidateSessionService);

  readonly tenantSlug = this.route.snapshot.paramMap.get('tenantSlug')!;

  /** Kept out of the template and out of any signal: it is only ever sent on Continue. */
  private token: string | null = this.readToken();

  readonly hasToken = signal(this.token !== null);
  readonly verifying = signal(false);
  readonly failed = signal(false);

  constructor() {
    if (this.route.snapshot.fragment !== null) {
      // Drop the fragment (and with it the token) from the address bar and history.
      void this.router.navigate([], {
        relativeTo: this.route,
        fragment: undefined,
        queryParamsHandling: 'preserve',
        replaceUrl: true,
      });
    }
  }

  onContinue(): void {
    if (this.verifying() || !this.token) {
      return;
    }
    const token = this.token;
    this.verifying.set(true);
    this.auth
      .apiV1PublicTenantSlugCandidateAuthVerifyPost({
        tenantSlug: this.tenantSlug,
        body: { token },
      })
      .subscribe({
        next: (session) => {
          this.token = null;
          this.session.start(session);
          void this.router.navigate(['/careers', this.tenantSlug, 'my', 'applications'], {
            replaceUrl: true,
          });
        },
        error: () => {
          // The token is single-use: whatever went wrong, it cannot be retried.
          this.token = null;
          this.hasToken.set(false);
          this.verifying.set(false);
          this.failed.set(true);
        },
      });
  }

  private readToken(): string | null {
    const fragment = this.route.snapshot.fragment;
    if (!fragment) {
      return null;
    }
    const token = new URLSearchParams(fragment).get('token');
    return token ? token : null;
  }
}
