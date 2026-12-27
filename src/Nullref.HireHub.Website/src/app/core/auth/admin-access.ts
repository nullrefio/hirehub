import { Permission } from './auth.models';

/**
 * The single source of truth for "may this user open the admin area". Holding ANY of these
 * permissions grants access (same OR semantics as roleGuard). Used by the `/admin` route data,
 * `AuthService.canAccessAdmin` and (through it) the app shell's Admin link, so the nav state and
 * the route guard cannot drift apart.
 *
 * Authorization stays permission-based: roles are per-tenant Guids (Admin/Recruiter/Manager are
 * only seeded defaults, and custom roles exist), so there is deliberately no role-name check.
 * The API enforces every admin endpoint independently; this list only drives UI/route gating.
 */
export const ADMIN_ACCESS_PERMISSIONS: readonly Permission[] = [
  Permission.ManageUsers,
  Permission.ManageRoles,
  Permission.ManageCustomFields,
  Permission.ManageCompanySettings,
  Permission.ManageOutcomeReasons,
  Permission.ManagePipelines,
  Permission.ManageAutomations,
  Permission.ManageRecordRetention,
  Permission.ManageApplicationIntegrity,
  Permission.ManageSourceSpend,
  // ExtendOffer: a caller holding ONLY this can still reach the offer-letter-template /
  // offer-decline-reason catalog editors under /admin (Chunk 11B).
  Permission.ExtendOffer,
];

/** Hover/aria text for the disabled Admin nav link. */
export const ADMIN_DENIED_MESSAGE = "You don't have admin privileges.";
