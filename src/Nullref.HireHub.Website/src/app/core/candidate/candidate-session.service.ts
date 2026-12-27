import { Injectable, computed, inject, signal } from '@angular/core';
import { SessionCache } from '../auth/session-cache';

const STORAGE_KEY = 'hirehub-candidate-session';

export interface CandidateSession {
  accessToken: string;
  expiresAtUtc: string;
  tenantSlug: string;
}

interface StoredCandidateSession {
  token: string;
  expiresAtUtc: string;
  tenantSlug: string;
}

/**
 * The candidate hub's own sign-in state, deliberately separate from AuthService (staff): a
 * different token, a different audience, a different storage area.
 *
 * The token lives in sessionStorage (not localStorage): it ends with the tab, so a candidate on
 * a shared computer is signed out when they close it, and it is never shared with other tabs.
 * It is bound to one tenant slug; a session for tenant A is not a session for tenant B.
 * Registered with SessionCache so a staff login/logout also clears it.
 */
@Injectable({ providedIn: 'root' })
export class CandidateSessionService {
  private readonly stored = signal<StoredCandidateSession | null>(this.read());

  readonly token = computed(() => this.stored()?.token ?? null);
  readonly expiresAtUtc = computed(() => this.stored()?.expiresAtUtc ?? null);
  readonly tenantSlug = computed(() => this.stored()?.tenantSlug ?? null);

  constructor() {
    inject(SessionCache).register(() => this.signOut());
  }

  /** The token, or null when there is none or it has expired. */
  validToken(): string | null {
    const s = this.stored();
    return s && !this.isExpired(s) ? s.token : null;
  }

  /** True only for an unexpired session that belongs to this tenant. */
  isSignedIn(tenantSlug: string): boolean {
    const s = this.stored();
    return (
      !!s &&
      !this.isExpired(s) &&
      s.tenantSlug.toLowerCase() === (tenantSlug ?? '').toLowerCase()
    );
  }

  start(session: CandidateSession): void {
    const value: StoredCandidateSession = {
      token: session.accessToken,
      expiresAtUtc: session.expiresAtUtc,
      tenantSlug: session.tenantSlug,
    };
    this.stored.set(value);
    try {
      sessionStorage.setItem(STORAGE_KEY, JSON.stringify(value));
    } catch {
      // Ignore storage errors; the in-memory signal still works for this page load.
    }
  }

  signOut(): void {
    this.stored.set(null);
    try {
      sessionStorage.removeItem(STORAGE_KEY);
    } catch {
      // Ignore storage errors.
    }
  }

  private isExpired(s: StoredCandidateSession): boolean {
    const expires = Date.parse(s.expiresAtUtc);
    return Number.isNaN(expires) || expires <= Date.now();
  }

  private read(): StoredCandidateSession | null {
    try {
      const raw = sessionStorage.getItem(STORAGE_KEY);
      if (!raw) return null;
      const v = JSON.parse(raw) as Partial<StoredCandidateSession>;
      if (
        typeof v?.token === 'string' &&
        typeof v.expiresAtUtc === 'string' &&
        typeof v.tenantSlug === 'string' &&
        Date.parse(v.expiresAtUtc) > Date.now()
      ) {
        return { token: v.token, expiresAtUtc: v.expiresAtUtc, tenantSlug: v.tenantSlug };
      }
      sessionStorage.removeItem(STORAGE_KEY);
      return null;
    } catch {
      return null;
    }
  }
}
