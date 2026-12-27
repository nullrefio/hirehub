import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '../auth/auth.service';
import { Permission } from '../auth/auth.models';

/**
 * Named roleGuard for historical/route-config continuity, but gates on effective PERMISSIONS,
 * not role names — the API's roles are Guids assigned per-tenant (Admin/Recruiter/Manager are
 * just the seeded defaults, not fixed identifiers), so "does this user have the ManageUsers
 * permission" is the only thing that's stable to check against.
 *
 * Usage: `{ path: 'admin', canActivate: [authGuard, roleGuard], data: { permissions: [Permission.ManageUsers] } }`.
 * Passes if the caller holds ANY of the listed permissions (falls back to /board otherwise).
 */
export const roleGuard: CanActivateFn = (route) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const requiredPermissions = (route.data['permissions'] as Permission[] | undefined) ?? [];

  if (requiredPermissions.length === 0 || auth.hasAnyPermission(requiredPermissions)) {
    return true;
  }

  return router.createUrlTree(['/board']);
};
