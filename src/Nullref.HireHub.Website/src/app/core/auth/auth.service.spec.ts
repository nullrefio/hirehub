import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { StaffLandingPageConstants } from '../../api/models/staff-landing-page-constants';
import { ADMIN_ACCESS_PERMISSIONS } from './admin-access';
import { CurrentUser, Permission } from './auth.models';
import { AuthService } from './auth.service';
import { SessionCache } from './session-cache';

const TOKEN_KEY = 'hirehub-token';
const USER_KEY = 'hirehub-user';

const user: CurrentUser = {
  userId: 'u1',
  email: 'a@b.c',
  firstName: 'A',
  lastName: 'B',
  tenantId: 't1',
  tenantSlug: 'acme',
  roleList: ['r1'],
  permissions: [Permission.ViewCandidates, Permission.ManageJobs],
};

describe('AuthService', () => {
  function create(): { service: AuthService; http: HttpTestingController } {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    return { service: TestBed.inject(AuthService), http: TestBed.inject(HttpTestingController) };
  }

  beforeEach(() => localStorage.clear());
  afterEach(() => {
    vi.restoreAllMocks();
    localStorage.clear();
  });

  it('establishSession (demo sign-in) stores the token like login does and chains GET /users/me', () => {
    const { service, http } = create();
    let result: CurrentUser | undefined;
    service.establishSession({ accessToken: 'demo-tok' }).subscribe((u) => (result = u));

    expect(service.token()).toBe('demo-tok');
    expect(localStorage.getItem(TOKEN_KEY)).toBe('demo-tok');
    http.expectOne(`${environment.apiBaseUrl}/users/me`).flush(user);
    expect(result).toEqual(user);
    expect(service.isAuthenticated()).toBe(true);
  });

  it('starts unauthenticated with empty storage', () => {
    const { service } = create();
    expect(service.isAuthenticated()).toBe(false);
    expect(service.token()).toBeNull();
    expect(service.currentUser()).toBeNull();
  });

  it('login stores the token, chains GET /users/me, persists the user and flips isAuthenticated', () => {
    const { service, http } = create();
    let result: CurrentUser | undefined;
    service.login({ email: 'a@b.c', password: 'pw' }).subscribe((u) => (result = u));

    const loginReq = http.expectOne(`${environment.apiBaseUrl}/auth/login`);
    expect(loginReq.request.method).toBe('POST');
    expect(loginReq.request.body).toEqual({ email: 'a@b.c', password: 'pw' });
    loginReq.flush({ accessToken: 'tok', expiresAtUtc: 'x', userId: 'u1', tenantId: 't1' });

    expect(service.token()).toBe('tok');
    expect(service.isAuthenticated()).toBe(true);
    expect(localStorage.getItem(TOKEN_KEY)).toBe('tok');

    http.expectOne(`${environment.apiBaseUrl}/users/me`).flush(user);
    expect(result).toEqual(user);
    expect(service.currentUser()).toEqual(user);
    expect(JSON.parse(localStorage.getItem(USER_KEY)!)).toEqual(user);
    http.verify();
  });

  it('login failure leaves the service unauthenticated', () => {
    const { service, http } = create();
    let failed = false;
    service.login({ email: 'a', password: 'b' }).subscribe({ error: () => (failed = true) });
    http
      .expectOne(`${environment.apiBaseUrl}/auth/login`)
      .flush({}, { status: 401, statusText: 'Unauthorized' });
    expect(failed).toBe(true);
    expect(service.isAuthenticated()).toBe(false);
    expect(localStorage.getItem(TOKEN_KEY)).toBeNull();
  });

  it('logout clears signals and storage', () => {
    localStorage.setItem(TOKEN_KEY, 'tok');
    localStorage.setItem(USER_KEY, JSON.stringify(user));
    const { service } = create();
    expect(service.isAuthenticated()).toBe(true);

    service.logout();

    expect(service.isAuthenticated()).toBe(false);
    expect(service.currentUser()).toBeNull();
    expect(localStorage.getItem(TOKEN_KEY)).toBeNull();
    expect(localStorage.getItem(USER_KEY)).toBeNull();
  });

  it('logout clears every registered session cache', () => {
    const { service } = create();
    const clear = vi.fn();
    TestBed.inject(SessionCache).register(clear);

    service.logout();

    expect(clear).toHaveBeenCalledTimes(1);
  });

  it('restores token and user from storage', () => {
    localStorage.setItem(TOKEN_KEY, 'tok');
    localStorage.setItem(USER_KEY, JSON.stringify(user));
    const { service } = create();
    expect(service.token()).toBe('tok');
    expect(service.currentUser()).toEqual(user);
  });

  it('tolerates a corrupt stored user', () => {
    localStorage.setItem(TOKEN_KEY, 'tok');
    localStorage.setItem(USER_KEY, '{not json');
    const { service } = create();
    expect(service.token()).toBe('tok');
    expect(service.currentUser()).toBeNull();
  });

  it('tolerates storage that throws', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('blocked');
    });
    vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(() => {
      throw new Error('blocked');
    });
    const { service } = create();
    expect(service.isAuthenticated()).toBe(false);
    expect(() => service.logout()).not.toThrow();
  });

  it('hasPermission / hasAnyPermission reflect the current user', () => {
    localStorage.setItem(USER_KEY, JSON.stringify(user));
    const { service } = create();
    expect(service.hasPermission(Permission.ManageJobs)).toBe(true);
    expect(service.hasPermission(Permission.ManageUsers)).toBe(false);
    expect(service.hasAnyPermission([Permission.ManageUsers, Permission.ViewCandidates])).toBe(true);
    expect(service.hasAnyPermission([Permission.ManageUsers])).toBe(false);
    expect(service.hasAnyPermission([])).toBe(false);
  });

  it('has no permissions when logged out', () => {
    const { service } = create();
    expect(service.hasPermission(Permission.ViewCandidates)).toBe(false);
  });
  describe('admin access and roles', () => {
    const adminUser: CurrentUser = {
      ...user,
      roleList: ['r-admin'],
      roles: [{ roleId: 'r-admin', name: 'Admin' }],
      permissions: Object.values(Permission),
    };
    const recruiterUser: CurrentUser = {
      ...user,
      roleList: ['r-rec'],
      roles: [{ roleId: 'r-rec', name: 'Recruiter' }],
      permissions: [
        Permission.ViewCandidates,
        Permission.EditCandidates,
        Permission.ViewKanbanBoard,
        Permission.MoveTicketStage,
        Permission.AssignTickets,
        Permission.ManageJobs,
      ],
    };

    function withStoredUser(u: CurrentUser | null) {
      localStorage.setItem(TOKEN_KEY, 'tok');
      if (u) localStorage.setItem(USER_KEY, JSON.stringify(u));
      return create();
    }

    it('canAccessAdmin is true for an admin and false for a Recruiter-like or signed-out user', () => {
      expect(withStoredUser(adminUser).service.canAccessAdmin()).toBe(true);
      TestBed.resetTestingModule();
      expect(withStoredUser(recruiterUser).service.canAccessAdmin()).toBe(false);
      TestBed.resetTestingModule();
      localStorage.clear();
      expect(create().service.canAccessAdmin()).toBe(false);
    });

    it('canAccessAdmin is true for a custom role holding just one admin permission, and reacts to logout', () => {
      const { service } = withStoredUser({ ...recruiterUser, permissions: [Permission.ExtendOffer] });
      expect(service.canAccessAdmin()).toBe(true);
      service.logout();
      expect(service.canAccessAdmin()).toBe(false);
    });

    it('the shared admin list covers every permission the admin route needs', () => {
      expect(ADMIN_ACCESS_PERMISSIONS).toContain(Permission.ManageUsers);
      expect(ADMIN_ACCESS_PERMISSIONS).toContain(Permission.ExtendOffer);
      expect(ADMIN_ACCESS_PERMISSIONS).not.toContain(Permission.ViewCandidates);
    });

    it('hasRole matches by role name case-insensitively and tolerates a cached user without roles', () => {
      const { service } = withStoredUser(recruiterUser);
      expect(service.hasRole('Recruiter')).toBe(true);
      expect(service.hasRole(' recruiter ')).toBe(true);
      expect(service.hasRole('Admin')).toBe(false);
      TestBed.resetTestingModule();
      expect(withStoredUser(user).service.hasRole('Admin')).toBe(false);
      TestBed.resetTestingModule();
      localStorage.clear();
      expect(create().service.hasRole('Admin')).toBe(false);
    });
  });

  describe('updateProfile', () => {
    it('PUTs the new name to /users/me and replaces the cached user with the response', () => {
      localStorage.setItem(TOKEN_KEY, 'tok');
      localStorage.setItem(USER_KEY, JSON.stringify(user));
      const { service, http } = create();

      let result: CurrentUser | undefined;
      service.updateProfile('Alex', 'Morgan').subscribe((u) => (result = u));
      const req = http.expectOne(`${environment.apiBaseUrl}/users/me`);
      expect(req.request.method).toBe('PUT');
      expect(req.request.body).toEqual({ firstName: 'Alex', lastName: 'Morgan' });
      req.flush({ ...user, firstName: 'Alex', lastName: 'Morgan' });

      expect(result?.firstName).toBe('Alex');
      expect(service.currentUser()?.lastName).toBe('Morgan');
      expect(JSON.parse(localStorage.getItem(USER_KEY)!).firstName).toBe('Alex');
      http.verify();
    });

    it('sends the start page only when one is given', () => {
      localStorage.setItem(TOKEN_KEY, 'tok');
      localStorage.setItem(USER_KEY, JSON.stringify(user));
      const { service, http } = create();

      service.updateProfile('Alex', 'Morgan', StaffLandingPageConstants.Board).subscribe();
      const req = http.expectOne(`${environment.apiBaseUrl}/users/me`);
      expect(req.request.body).toEqual({ firstName: 'Alex', lastName: 'Morgan', landingPage: 'Board' });
      req.flush({ ...user, landingPage: 'Board' });
      expect(service.currentUser()?.landingPage).toBe('Board');
      http.verify();
    });

    it('keeps the cached user unchanged when the save fails', () => {
      localStorage.setItem(TOKEN_KEY, 'tok');
      localStorage.setItem(USER_KEY, JSON.stringify(user));
      const { service, http } = create();

      service.updateProfile('Alex', 'Morgan').subscribe({ error: () => undefined });
      http.expectOne(`${environment.apiBaseUrl}/users/me`).flush({}, { status: 500, statusText: 'Server Error' });

      expect(service.currentUser()).toEqual(user);
    });
  });

  describe('refreshSession (app start)', () => {
    it('does nothing without a token', () => {
      const { service, http } = create();
      let result: CurrentUser | null | undefined;
      service.refreshSession().subscribe((u) => (result = u));
      http.expectNone(`${environment.apiBaseUrl}/users/me`);
      expect(result).toBeNull();
    });

    it('replaces a stale cached user with the fresh GET /users/me result and re-persists it', () => {
      const stale: CurrentUser = { ...user, permissions: [Permission.ManageUsers], roles: [{ roleId: 'r1', name: 'Admin' }] };
      localStorage.setItem(TOKEN_KEY, 'tok');
      localStorage.setItem(USER_KEY, JSON.stringify(stale));
      const { service, http } = create();
      expect(service.canAccessAdmin()).toBe(true);

      service.refreshSession().subscribe();
      http.expectOne(`${environment.apiBaseUrl}/users/me`).flush(user);

      expect(service.currentUser()).toEqual(user);
      expect(service.canAccessAdmin()).toBe(false);
      expect(JSON.parse(localStorage.getItem(USER_KEY)!)).toEqual(user);
      http.verify();
    });

    it('clears the session when the stored token is rejected with 401', () => {
      localStorage.setItem(TOKEN_KEY, 'tok');
      localStorage.setItem(USER_KEY, JSON.stringify(user));
      const { service, http } = create();

      service.refreshSession().subscribe();
      http.expectOne(`${environment.apiBaseUrl}/users/me`).flush({}, { status: 401, statusText: 'Unauthorized' });

      expect(service.isAuthenticated()).toBe(false);
      expect(service.currentUser()).toBeNull();
      expect(localStorage.getItem(USER_KEY)).toBeNull();
    });

    it('keeps the cached user when the refresh fails for a non-401 reason', () => {
      localStorage.setItem(TOKEN_KEY, 'tok');
      localStorage.setItem(USER_KEY, JSON.stringify(user));
      const { service, http } = create();

      service.refreshSession().subscribe();
      http.expectOne(`${environment.apiBaseUrl}/users/me`).flush({}, { status: 500, statusText: 'Server Error' });

      expect(service.isAuthenticated()).toBe(true);
      expect(service.currentUser()).toEqual(user);
    });

    it('ignores a refresh result that lands after logout', () => {
      localStorage.setItem(TOKEN_KEY, 'tok');
      localStorage.setItem(USER_KEY, JSON.stringify(user));
      const { service, http } = create();

      service.refreshSession().subscribe();
      service.logout();
      http.expectOne(`${environment.apiBaseUrl}/users/me`).flush(user);

      expect(service.currentUser()).toBeNull();
      expect(localStorage.getItem(USER_KEY)).toBeNull();
    });
  });
});
