/** Wire models for the machine-to-machine API token admin endpoints (`/api-tokens`, gated
 * server-side by ManageCompanySettings). Hand-written until the generated client is
 * regenerated from the backend swagger. Dates are ISO-8601 UTC strings. */
export interface ApiTokenModel {
  id: string;
  name: string;
  description?: string | null;
  createdAt: string;
  createdBy?: string | null;
  expiresAt?: string | null;
  lastUsedAt?: string | null;
  isExpired: boolean;
  /** Null/absent for tokens created before Chunk 46b: they can only call /ping. */
  integrationClientId?: string | null;
  integrationClientName?: string | null;
}

export interface CreateApiTokenModel {
  name: string;
  description?: string | null;
  /** Explicit expiry (ISO-8601 UTC); omitted/null lets the server default to now + 365 days. */
  expiresAt?: string | null;
  neverExpires: boolean;
  /** Required: the integration client (board) this token belongs to. */
  integrationClientId: string;
}

/** `token` is the plaintext secret: returned by the create call only, never again. */
export interface CreatedApiTokenModel {
  token: string;
  apiToken: ApiTokenModel;
}
