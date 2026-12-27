import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, catchError, of, switchMap, tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { StaffLandingPageConstants } from '../../api/models/staff-landing-page-constants';
import { ADMIN_ACCESS_PERMISSIONS } from './admin-access';
import { CurrentUser, LoginRequest, LoginResponse, Permission } from './auth.models';
import { SessionCache } from './session-cache';

const TOKEN_STORAGE_KEY = 'hirehub-token';
const USER_STORAGE_KEY = 'hirehub-user';

/**
 * Holds auth state in memory (signals) for the lifetime of the app, and mirrors the
 * token/current-user to localStorage so a page refresh does not force a re-login.
 *
 * Tradeoff: localStorage is readable by any script on the page (XSS risk) and is not shared
 * across tabs safely for logout. A production hardening pass should move to an httpOnly
 * refresh-token cookie issued by the API, with this in-memory signal holding only the
 * short-lived access token. See AGENTS.md for the full writeup.
 *
 * The real backend JWT (TokenService) carries only UserId/Email — no roles or permissions — so
 * login() always chains a GET /users/me call to learn the caller's roleList/effective
 * permissions before the session is considered established. Authorization/route gating goes
 * through hasPermission(...) against the API's PermissionConstants union. `hasRole(name)` exists
 * for display/UX only (roles are per-tenant, renameable Guid-keyed rows) and is NOT authoritative.
 *
 * The cached user (signal + localStorage `hirehub-user`) is refreshed from GET /users/me at app
 * start (see refreshSession, wired in app.config.ts) and cleared by logout().
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly sessionCache = inject(SessionCache);

  private readonly tokenSignal = signal<string | null>(this.readStoredToken());
  private readonly userSignal = signal<CurrentUser | null>(this.readStoredUser());

  readonly token = computed(() => this.tokenSignal());
  readonly currentUser = computed(() => this.userSignal());
  readonly isAuthenticated = computed(() => this.tokenSignal() !== null);
  /** True when the caller holds any permission in ADMIN_ACCESS_PERMISSIONS (same rule as the
   *  `/admin` route guard). Drives the enabled/disabled Admin link in the shell. */
  readonly canAccessAdmin = computed(() => this.hasAnyPermission([...ADMIN_ACCESS_PERMISSIONS]));

  login(request: LoginRequest): Observable<CurrentUser> {
    return this.http
      .post<LoginResponse>(`${environment.apiBaseUrl}/auth/login`, request)
      .pipe(switchMap((response) => this.establishSession(response)));
  }

  /** Turns a successful login response into a signed-in session: clears the previous session's
   *  cache, stores the token, then chains GET /users/me. Shared by the password form and the
   *  demo pick-and-click sign-in (both receive the same LoginResponse shape). */
  establishSession(response: Pick<LoginResponse, 'accessToken'>): Observable<CurrentUser> {
    // A new session must never see a previous session's cached data.
    this.sessionCache.clearAll();
    this.tokenSignal.set(response.accessToken);
    this.persistToken(response.accessToken);
    return this.fetchCurrentUser();
  }

  /** Re-fetches the caller's profile/permissions from the API (GET /users/me) — used right
   *  after login, and can be re-called after an admin action that might change the caller's own
   *  roles (rare, but cheap to support). */
  fetchCurrentUser(): Observable<CurrentUser> {
    return this.http.get<CurrentUser>(`${environment.apiBaseUrl}/users/me`).pipe(
      tap((user) => this.setUser(user)),
    );
  }

  /** Saves the caller's own first/last name and, when given, their start page (PUT /users/me — open
   *  to any authenticated user, it can change nothing but those) and replaces the cached user with
   *  the refreshed profile the API returns. `landingPage` is sent only when provided, so a name-only
   *  save leaves the setting alone. */
  updateProfile(firstName: string, lastName: string, landingPage?: StaffLandingPageConstants): Observable<CurrentUser> {
    const body = landingPage ? { firstName, lastName, landingPage } : { firstName, lastName };
    return this.http
      .put<CurrentUser>(`${environment.apiBaseUrl}/users/me`, body)
      .pipe(tap((user) => this.setUser(user)));
  }

  /** Re-validates the cached user against GET /users/me when a token already exists (app start),
   *  so a localStorage copy left stale by a role change is corrected. No-op without a token, so
   *  it never double-fetches around login (establishSession does its own fetch). A result that
   *  lands after the token changed (logout / new login) is ignored. A 401 means the stored token
   *  is dead, so the session is cleared; any other failure keeps the cached copy. Never throws. */
  refreshSession(): Observable<CurrentUser | null> {
    const token = this.tokenSignal();
    if (!token) {
      return of(null);
    }
    return this.http.get<CurrentUser>(`${environment.apiBaseUrl}/users/me`).pipe(
      tap((user) => {
        if (this.tokenSignal() === token) {
          this.setUser(user);
        }
      }),
      catchError((error: { status?: number }) => {
        if (error?.status === 401 && this.tokenSignal() === token) {
          this.logout();
        }
        return of(null);
      }),
    );
  }

  logout(): void {
    this.sessionCache.clearAll();
    this.tokenSignal.set(null);
    this.userSignal.set(null);
    try {
      localStorage.removeItem(TOKEN_STORAGE_KEY);
      localStorage.removeItem(USER_STORAGE_KEY);
    } catch {
      // Ignore storage errors.
    }
  }

  hasPermission(permission: Permission): boolean {
    return this.userSignal()?.permissions.includes(permission) ?? false;
  }

  hasAnyPermission(permissions: Permission[]): boolean {
    return permissions.some((p) => this.hasPermission(p));
  }

  /** Case-insensitive check on a role's display name (from GET /users/me `roles`). For display
   *  and UX only, NOT authoritative: role names are tenant-defined and renameable, so gate access
   *  with hasPermission/hasAnyPermission (the API enforces permissions, never role names). */
  hasRole(name: string): boolean {
    const wanted = name.trim().toLowerCase();
    return (this.userSignal()?.roles ?? []).some((r) => r.name.trim().toLowerCase() === wanted);
  }

  private setUser(user: CurrentUser): void {
    this.userSignal.set(user);
    try {
      localStorage.setItem(USER_STORAGE_KEY, JSON.stringify(user));
    } catch {
      // Ignore storage errors; the in-memory signal still works for this session.
    }
  }

  private persistToken(token: string): void {
    try {
      localStorage.setItem(TOKEN_STORAGE_KEY, token);
    } catch {
      // Ignore storage errors; the in-memory signal still works for this session.
    }
  }

  private readStoredToken(): string | null {
    try {
      return localStorage.getItem(TOKEN_STORAGE_KEY);
    } catch {
      return null;
    }
  }

  private readStoredUser(): CurrentUser | null {
    try {
      const raw = localStorage.getItem(USER_STORAGE_KEY);
      return raw ? (JSON.parse(raw) as CurrentUser) : null;
    } catch {
      return null;
    }
  }
}
