# Nullref.HireHub.DataStorage.AdminDataContext

The global Admin DB — one PostgreSQL schema, cross-tenant registry data only.

## Entities

- `Entity/Tenant.cs` — one row per HireHub tenant. No Azure AD integration-mapping fields,
  since HireHub has no external IdP (CONVENTIONS.md §6). `IsCreated`/`HasCreationError`/`CreationErrorReason` track provisioning state, set by
  `TenantProvisioningService` (Services.Core/Features/Tenant).
- `Entity/UserMapping.cs` — the Email→Tenant lookup row `UserFederationMiddleware`
  (RestApi/Middleware) queries on every authenticated request. PK is `UserId` (not `Id`) —
  shared 1:1 with the matching `UserAccount.UserId` in that tenant's own schema
  (TenantDataContext). Whenever a `UserAccount` is created (`UserAccountService.CreateAsync`,
  `TenantProvisioningService.CreateTenantAsync`), a matching `UserMapping` row with the SAME
  `UserId` is created here in the same logical operation.

## `AdminDataContext.cs`

Plain `Microsoft.EntityFrameworkCore.DbContext` (see "Open design decisions" below), snake_case
physical naming via `EFCore.NamingConventions`. `AdminDataContextOptionsExtensions.
UseHireHubAdminNpgsql(connectionString)` is the one place `UseNpgsql`/naming-convention/migrations-
assembly wiring happens — every other project builds its `DbContextOptions<AdminDataContext>`
through this extension rather than calling `UseNpgsql` directly.

## Open design decisions

**Derives from `Microsoft.EntityFrameworkCore.DbContext`, not `Nullref.EFCore.Extensions.
ContextBase`.** `ContextBase`/`TenantContextBase<T>` are real, compiled types in
`Nullref.EFCore.Extensions` with audit-field-on-save and `IContextStartup`-driven connection
wiring, but adopting them fully would mean also adopting their (unconfirmed, not decompiled in
depth here) startup/tenant-switching machinery on top of this scaffold's own explicit
schema-per-tenant design (see `Nullref.HireHub.DataStorage.TenantDataContext/AGENTS.md`). Kept
the DbContexts plain and explicit instead — a smaller, fully-understood surface for Phase 1.

> **2026-09-21 correction.** The paragraph above describes the original scaffold. The code has since
> moved: `AdminDataContext` now derives from `Nullref.EFCore.Extensions.ContextBase`, and
> `TenantDataContext` from `TenantContextBase<Guid>`. Whether that makes `[PrimaryKeyExtended]`
> active is **unverified** — keep the explicit `HasKey` call below until someone confirms it.
> See root `AGENTS.md` item 7.

**Consequence: `[PrimaryKeyExtended]` is inert here, so `UserMapping.UserId` needs an explicit
`HasKey` call.** The attribute is real (`Nullref.EFCore.Extensions.Attributes.
PrimaryKeyExtendedAttribute`) and is kept on every entity as accurate, convention-following
documentation of intent (CONVENTIONS.md §10), but EF Core only picks it up through a model
convention that (as far as this scaffold could confirm) lives on `ContextBase`'s pipeline, which
isn't in use here. `Tenant.Id` is picked up automatically by EF's own "Id" naming convention;
`UserMapping.UserId` is not, so `AdminDataContext.OnModelCreating` calls
`b.HasKey(x => x.UserId)` explicitly. If HireHub later adopts `ContextBase` directly, this
explicit call (and the equivalent one in TenantDataContext for `UserAccount.UserId`) can be
removed.

## Migrations

No migrations have been generated for this scaffold beyond the initial `InitialCreate` in the
sibling `Nullref.HireHub.DataStorage.AdminDataContext.Migrations` project — run `dotnet ef
migrations add <Name>` there after schema changes.


## Chunk 6 — `Tenant.Slug` (2026-09-21)

**New `Tenant.Slug`** (`[Required] [MaxLength(80)]`, unique-indexed) — a URL-safe identifier
generated server-side by `TenantProvisioningService.GenerateUniqueSlug` at tenant-creation time
from the tenant's `CompanyName` (`Services.Core/Features/Tenant/Utilities/SlugGenerator.cs`:
lowercase, strip everything but `[a-z0-9]`, collapse runs to a single `-`, trim, fall back to
literal `"tenant"` if that leaves nothing, truncate to fit; a collision appends `-2`, `-3`, … and
truncates the base further if needed to keep the whole thing under `MaxLengthValues.Slug`).
**Immutable once set** — nothing in this chunk updates an existing `Tenant.Slug`, and nothing
should: it is the one thing an anonymous request has to resolve a tenant at all
(`PublicTenantResolutionMiddleware`, `RestApi/AGENTS.md`), so changing it silently breaks every
link a candidate or an external job board already has to that tenant's career site. If a rename
capability is ever wanted, it needs its own deliberate design (redirect from the old slug, at
minimum), not a plain column update.

Existing tenants created before this chunk have no `Slug` value — the migration is not yet
generated (see `ROADMAP.md`'s Chunk 6 log entry), and backfilling `Slug` for tenants that predate
this column is an open item for whoever generates and applies that migration on Windows.


## Chunk 45 — `ApiToken` (2026-09-29)

New `ApiToken : AuditableEntityBase` (`Entity/ApiToken.cs`, `DbSet<ApiToken> ApiToken`,
`Configuration/ApiTokenConfiguration.cs`): a machine-to-machine API credential of one tenant.
Lives here (Admin DB) because a presented token must resolve to a tenant before any tenant schema
opens. Stores ONLY `TokenHash` (SHA-256 lowercase hex, unique index declared fluently, as for
`Tenant.Slug`/`UserMapping.Email`, because the attribute does not reliably reach the migration);
`ExpiresAt` null = never; `LastUsedAt` written best-effort at most once per cache TTL;
`CreatedByName` is the creating admin's display name, its own column because this context has no
per-caller stamping so the base `CreatedBy` stays empty. `TenantId` is a plain indexed Guid (no FK,
like `UserMapping.TenantId`). See `Services.Core/AGENTS.md` (Chunk 45) for the behaviour and gaps
(notably: no tenant-deletion cleanup exists for this table).

## Chunk 46b — `ApiToken.IntegrationClientId` (2026-09-30)

`ApiToken` gains `Guid? IntegrationClientId`: the tenant-schema `IntegrationClient` the token acts as. **No foreign key** (the client is in
the tenant schema, this row in the Admin DB) and no index (the token is found by hash; the client's tokens are listed with the tenant filter,
a handful of rows per tenant). Null = a legacy Chunk 45 token: still valid, but the IntegrationApi answers 403 `token_not_bound_to_client` for
it everywhere except `GET /ping`. There is no re-bind operation, by design of the spec. Migration `20260930100100_AddApiTokenIntegrationClient`
(one nullable `uuid` column); see the Migrations project. Because nothing enforces the reference, a client id that no longer resolves is
possible (nothing deletes clients today; the IntegrationApi treats a missing client like an inactive one).
