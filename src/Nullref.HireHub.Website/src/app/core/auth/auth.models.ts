import { StaffLandingPageConstants } from '../../api/models/staff-landing-page-constants';

export interface LoginRequest {
  email: string;
  password: string;
}

/** Matches the real backend `LoginResponseModel` (AuthController POST /auth/login) exactly —
 *  no nested user object, and deliberately no roles/permissions: the JWT carries only
 *  UserId/Email (see the API's TokenService), so the app calls GET /users/me right after login
 *  to learn who the caller is and what they're allowed to do. */
export interface LoginResponse {
  accessToken: string;
  expiresAtUtc: string;
  userId: string;
  tenantId: string;
}

/** Matches the real backend `CurrentUserModel` (GET /api/v1/users/me) exactly. `permissions` is
 *  a list of PermissionConstants enum values serialized as their STRING names (a global
 *  `JsonStringEnumConverter` is registered in Program.cs — see RestApi/AGENTS.md), e.g.
 *  `"ViewCandidates"`, not an ordinal.
 *
 *  **Bug fixed here (found while researching Chunk 14, 2026-09-24):** the `Permission` enum
 *  below was originally written as a NUMERIC enum (`ViewCandidates = 0`, ...), predating the
 *  global `JsonStringEnumConverter` commit (`2ef12cd`) — this file's own prior doc comment even
 *  said so explicitly ("serialized as integers ... no JsonStringEnumConverter is registered"),
 *  which was true when written and has been stale since that commit. Because
 *  `AuthService.hasPermission()` does a strict `.includes()` check between this enum's values
 *  and the raw strings the API actually returns, every permission check in the app — every
 *  `roleGuard`-gated route, every `hasPermission()`/`hasAnyPermission()` template check — would
 *  always evaluate false at runtime, regardless of the caller's real permissions. This is a
 *  runtime-only mismatch invisible to `tsc`/`ng build`/`ng lint` (all pure static/compile
 *  checks), which is why it was never caught by any prior chunk's verification pass. Fixed by
 *  retyping `Permission` to a string enum mirroring `PermissionConstants`
 *  (`Nullref.HireHub.DataStorage.Domain.Types/Constants.cs`) member-for-member — same fix
 *  shape already applied to `StageKind` in Chunk 9 (`shared/models/pipeline.ts`) for the
 *  identical underlying bug class. Also adds `ManageAutomations`/`ManageRecordRetention`/
 *  `ManageApplicationIntegrity` (permission ids 44-46), added to the backend enum after this
 *  file was first written and never added here — several "design notes only" chunks
 *  (17/21/22) explicitly called out their absence in Website/AGENTS.md; present now for
 *  whoever builds those chunks' Angular UI. */
export interface CurrentUser {
  userId: string;
  email: string;
  firstName: string;
  lastName: string;
  tenantId: string;
  /** The caller's own tenant's public slug (added 2026-09-25, Chunk 10 staff-facing
   *  follow-up) -- lets any authenticated page build a public link (e.g.
   *  `/scheduling/{tenantSlug}/{token}`) without needing ManageCompanySettings, which
   *  GET /company is gated behind. See CurrentUserModel.TenantSlug's own doc comment. */
  tenantSlug: string;
  roleList: string[];
  /** Roles resolved to display names by GET /users/me (id + name). Optional because a copy
   *  cached in localStorage by an older build lacks it until the app-start refresh replaces it.
   *  For display/UX only, never authorization (see AuthService.hasRole). */
  roles?: CurrentUserRole[];
  permissions: Permission[];
  /** Where the staff sign-in lands (Chunk 55a): 'Desk' (the default) or 'Board'. Optional because a copy cached by an older build lacks it; absent means the desk. */
  landingPage?: StaffLandingPageConstants;
}

/** Matches the backend `CurrentUserRoleModel` (an entry of `CurrentUserModel.Roles`). */
export interface CurrentUserRole {
  roleId: string;
  name: string;
}

/** Mirrors Nullref.HireHub.DataStorage.Domain.Types.PermissionConstants member-for-member by
 *  NAME (string enum, matching the API's JsonStringEnumConverter output) — same shape as the
 *  generated `api/models/permission-constants.ts`, kept as its own hand-rolled type here (not
 *  imported from `api/`) because `Permission` is used in route `data`/guard code that predates
 *  this app's later, narrower precedent of importing a generated enum type directly (see
 *  CONVENTIONS.md A7's exception list) — not revisited here since it's out of scope for this
 *  bug fix. Do not rename any member without updating the backend enum to match. */
export enum Permission {
  ViewCandidates = 'ViewCandidates',
  EditCandidates = 'EditCandidates',
  ViewKanbanBoard = 'ViewKanbanBoard',
  MoveTicketStage = 'MoveTicketStage',
  AssignTickets = 'AssignTickets',
  ManageJobs = 'ManageJobs',
  ManageUsers = 'ManageUsers',
  ManageRoles = 'ManageRoles',
  ManageCustomFields = 'ManageCustomFields',
  ManageCompanySettings = 'ManageCompanySettings',
  ManagePipelines = 'ManagePipelines',
  ViewConfidentialJobs = 'ViewConfidentialJobs',
  ViewConfidentialFields = 'ViewConfidentialFields',
  ViewDemographicAggregates = 'ViewDemographicAggregates',
  ViewAuditLog = 'ViewAuditLog',
  ApproveOpenings = 'ApproveOpenings',
  ManageOutcomeReasons = 'ManageOutcomeReasons',
  ViewScorecards = 'ViewScorecards',
  SubmitScorecard = 'SubmitScorecard',
  ViewCompensation = 'ViewCompensation',
  ExtendOffer = 'ExtendOffer',
  ApproveOffer = 'ApproveOffer',
  ViewAnalytics = 'ViewAnalytics',
  ManageAutomations = 'ManageAutomations',
  ManageRecordRetention = 'ManageRecordRetention',
  ManageApplicationIntegrity = 'ManageApplicationIntegrity',
  ViewRates = 'ViewRates',
  /** Chunk 57a: add and change clients, their facilities and business contacts. Reading them needs only a signed-in staff user. */
  ManageClients = 'ManageClients',
  /** Chunk 67b: mark or clear a clinician as Do Not Return at a facility or client. */
  ManageDoNotReturn = 'ManageDoNotReturn',
  /** Chunk 69: enter and edit monthly advertising spend per source (Admin > Source Spend). Seeing the amounts also needs ViewRates. */
  ManageSourceSpend = 'ManageSourceSpend',
}
