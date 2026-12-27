/** Wire models for the integration-client admin endpoints (`/integration-clients`, gated
 * server-side by ManageCompanySettings). Hand-written until the generated client is regenerated
 * from the backend swagger. Dates are ISO-8601 UTC strings. */
export interface IntegrationClientTokenModel {
  id: string;
  name: string;
  expiresAt?: string | null;
  lastUsedAt?: string | null;
  isExpired: boolean;
}

/** One external role key of the client's site mapped to a HireHub role (Integration API user sync). */
export interface IntegrationClientUserRoleModel {
  externalRole: string;
  roleId: string;
  roleName?: string | null;
}

export interface IntegrationClientModel {
  id: string;
  name: string;
  /** Immutable after creation. */
  slug: string;
  sourceLabel: string;
  isActive: boolean;
  defaultPipelineId?: string | null;
  defaultPipelineName?: string | null;
  defaultRecruiterUserId?: string | null;
  defaultRecruiterName?: string | null;
  description?: string | null;
  /** Opt-in: the client may read every public HireHub posting (`/postings`). Off by default. */
  canReadPostings: boolean;
  /** Opt-in: the client may create/update/deactivate its own site users through `/users`. Off by default (403 `users_not_enabled`). */
  canManageUsers: boolean;
  /** Pushed users with no password yet get an invitation email. */
  sendUserInvites: boolean;
  /** A push may adopt an existing, non-integration HireHub account with the same email. */
  linkExistingUsers: boolean;
  /** Role given to a pushed user who names no external role; null = the built-in fallback role. */
  defaultUserRoleId?: string | null;
  defaultUserRoleName?: string | null;
  userRoleMapping?: IntegrationClientUserRoleModel[] | null;
  createdAt: string;
  /** Latest `lastUsedAt` across the client's tokens; null when never used. */
  lastSeenAt?: string | null;
  tokens: IntegrationClientTokenModel[];
}

export interface CreateIntegrationClientModel {
  name: string;
  slug: string;
  sourceLabel: string;
  defaultPipelineId?: string | null;
  defaultRecruiterUserId?: string | null;
  description?: string | null;
  canReadPostings: boolean;
  canManageUsers?: boolean | null;
  sendUserInvites?: boolean | null;
  linkExistingUsers?: boolean | null;
  defaultUserRoleId?: string | null;
  /** Update only: true removes the stored default role (null alone means "unchanged"). */
  clearDefaultUserRole?: boolean;
  /** Null/omitted = unchanged on update; an array replaces the whole mapping. */
  userRoleMapping?: IntegrationClientUserRoleModel[] | null;
}

/** Same as create, without the slug (immutable). */
export type UpdateIntegrationClientModel = Omit<CreateIntegrationClientModel, 'slug'>;
