import { Injectable, Injector, inject } from '@angular/core';
import { PublicReferralService } from '../../api/services/public-referral.service';

/** What a referral code looks like (the server's is 12 characters of base32); anything else in `?ref=` is ignored. */
const CODE_PATTERN = /^[A-Za-z0-9-]{8,40}$/;
const STORAGE_PREFIX = 'hirehub.referral.';

/**
 * Remembers the `?ref=` code of a candidate's referral link while the visitor browses a tenant's career site, so the application form can send it
 * (`SubmitApplicationModel.referralCode`) even after the visitor moved from the board to a job to the form. The code lives in sessionStorage, per
 * tenant slug, and is never shown. The first time a code is seen it is reported once as "opened" (fire and forget: a failure never reaches the visitor).
 * Whether a code is any good is the server's call, so this never validates beyond its shape.
 */
@Injectable({ providedIn: 'root' })
export class ReferralLinkService {
  private readonly injector = inject(Injector);

  /** Takes in the `ref` query value of the page being shown (null when there is none) and returns the code to apply with, or null. */
  resolve(tenantSlug: string, fromUrl: string | null | undefined): string | null {
    const incoming = fromUrl && CODE_PATTERN.test(fromUrl.trim()) ? fromUrl.trim() : null;
    const stored = this.read(tenantSlug);
    if (incoming && incoming !== stored) {
      this.write(tenantSlug, incoming);
      this.reportOpened(tenantSlug, incoming);
      return incoming;
    }
    return stored;
  }

  private reportOpened(tenantSlug: string, code: string): void {
    try {
      this.injector
        .get(PublicReferralService)
        .apiV1PublicTenantSlugReferralsCodeOpenedPost({ tenantSlug, code })
        .subscribe({
          // eslint-disable-next-line @typescript-eslint/no-empty-function -- reporting a visit must never block or bother the visitor
          error: () => {},
        });
    } catch {
      // No HTTP stack (a bare test, a prerender): nothing to report to.
    }
  }

  private read(tenantSlug: string): string | null {
    try {
      const value = sessionStorage.getItem(STORAGE_PREFIX + tenantSlug);
      return value && CODE_PATTERN.test(value) ? value : null;
    } catch {
      return null;
    }
  }

  private write(tenantSlug: string, code: string): void {
    try {
      sessionStorage.setItem(STORAGE_PREFIX + tenantSlug, code);
    } catch {
      // Private mode or storage blocked: the code still travels on the Apply link.
    }
  }
}
