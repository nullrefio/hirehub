import { TestBed } from '@angular/core/testing';
import {
  ActivatedRouteSnapshot,
  Router,
  RouterStateSnapshot,
  UrlTree,
  provideRouter,
} from '@angular/router';
import { Permission } from '../auth/auth.models';
import { AuthService } from '../auth/auth.service';
import { ADMIN_ACCESS_PERMISSIONS } from '../auth/admin-access';
import { roleGuard } from './role.guard';

describe('roleGuard', () => {
  const hasAnyPermission = vi.fn<(p: Permission[]) => boolean>();

  beforeEach(() => {
    hasAnyPermission.mockReset();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: AuthService, useValue: { hasAnyPermission } }],
    });
  });

  const run = (data: Record<string, unknown>) =>
    TestBed.runInInjectionContext(() =>
      roleGuard({ data } as unknown as ActivatedRouteSnapshot, {} as RouterStateSnapshot),
    );

  it('allows when the route declares no permissions', () => {
    expect(run({})).toBe(true);
    expect(run({ permissions: [] })).toBe(true);
    expect(hasAnyPermission).not.toHaveBeenCalled();
  });

  it('allows when the user holds any required permission', () => {
    hasAnyPermission.mockReturnValue(true);
    const required = [Permission.ManageUsers, Permission.ManageRoles];
    expect(run({ permissions: required })).toBe(true);
    expect(hasAnyPermission).toHaveBeenCalledWith(required);
  });

  it('redirects to /board when the user holds none of the permissions', () => {
    hasAnyPermission.mockReturnValue(false);
    const result = run({ permissions: [Permission.ManageUsers] });
    expect(result).toBeInstanceOf(UrlTree);
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe('/board');
  });

  it('sends a non-admin who opens /admin directly to /board, passing the shared admin permission list', () => {
    hasAnyPermission.mockReturnValue(false);
    const result = run({ permissions: ADMIN_ACCESS_PERMISSIONS });
    expect(hasAnyPermission).toHaveBeenCalledWith(ADMIN_ACCESS_PERMISSIONS);
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe('/board');
  });
});
