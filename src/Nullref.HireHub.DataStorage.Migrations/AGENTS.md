# Nullref.HireHub.DataStorage.Migrations

The master migration **runner** — a console app (`OutputType=Exe`), not a library of migration
files itself (those live in `AdminDataContext.Migrations`/`TenantDataContext.Migrations`).

## Corrected 2026-09-21 — this used to describe a design that was never actually built

This section previously said the exact runner implementation couldn't be found in the checkout
this scaffold was researched from, and sketched a "clean, minimal design of our own" — a bare
`context.Database.MigrateAsync()` per schema. That sketch is **not what the code does**, and the
mismatch was only caught while implementing `TIER0-CHUNK3-SPEC.md` (which had copied the same
wrong description into its own Step 7, since corrected there too). Read the real mechanism below,
not the historical note above it.

## What this project actually does

1. `MigrateAdmin` — builds `AdminDataContext.Migrations.InstallerWorker` and runs it against the
   fixed `"admin"` schema, using `configuration["ConnectionString"]`.
2. `MigrateAllTenants` — reads every row from `admin.Tenant`, then calls `MigrateTenant` for each
   one.
3. `MigrateTenant(tenantConnectionString, tenantId, ...)` — builds
   `TenantDataContext.Migrations.InstallerWorker` and runs it for that `tenantId`. The worker
   (`DataStorage.MigrationBase.InstallerWorker<TDatabase>`) is doing real provisioning work, not
   just an EF migrate: it creates the Postgres **schema** (`TenantDataContext.SchemaNameFor`,
   `t_{tenantId:N}`) if missing, a **same-named Postgres role scoped to just that schema**
   (defense in depth — one tenant's role can never see another tenant's schema even if the
   application layer had a bug), a custom **collation**, and a set of least-privilege **grants**
   (`CONNECT` on the database, `USAGE`/`CREATE` on the schema, table/sequence privileges, plus
   `ALTER DEFAULT PRIVILEGES` so tables created by later migrations inherit them automatically).
   It then reconnects as that schema-scoped role, with `SearchPath` set to that schema (plus
   `public`), and runs EF `Database.Migrate()`, followed by any embedded SQL scripts
   (`ScriptRunner`) and one-time code migrations (`ManualRunner`), all inside transactions. EF's
   own migrations-history table lives inside each tenant's own schema (`TenantMigrationContext`
   overrides it to `"__ef_tenant_migration"`), so each schema independently tracks what it has
   applied — re-running this runner against all tenants is safe and idempotent.

   **Corrected 2026-09-21 — this section used to credit a `TenantModelCacheKeyFactory` for
   making step 3 schema-correct per tenant.** That was wrong on two counts: the class no longer
   exists, and even when it did, it couldn't have done what was claimed — an already-generated
   `Migration.Up()` replays literal, static operations, so a design-time model-cache key can't
   retarget its schema at runtime. What actually makes step 3 correct per tenant now is that
   `TenantDataContext`/`DemographicDataContext` never call `HasDefaultSchema` (schema-agnostic
   model, the reference project's `TenantDataContext` pattern, copied wholesale) — the generated migration
   has no schema qualifier at all, so the `SearchPath` set two paragraphs up is what routes it
   into the right schema, the same way for every tenant.

`TenantProvisioningService` (`Services.Core/Features/Tenant`) calls
`Migrations.Program.MigrateTenant` directly (this project is a normal project reference, not
re-implemented) right after inserting a new `Tenant` row, so a brand-new tenant's schema — with
its role, grants and collation — exists before seeding runs.

As of `TIER0-CHUNK3-SPEC.md`, a `DemographicDataContext.Migrations.InstallerWorker` mirrors this
exact mechanism for the `d_{tenantId:N}` demographic schema, and `Migrations.Program` gains a
sibling `MigrateDemographic` called alongside `MigrateTenant` in both this runner's
`MigrateAllTenants` and `TenantProvisioningService.CreateTenantAsync`. See that spec and
`DemographicDataContext.Migrations/AGENTS.md` for its own detail — not duplicated here.

## Running it standalone

```
cd Nullref.HireHub.DataStorage.Migrations
dotnet run                       # migrates Admin, then every existing tenant
```

Reads `ConnectionString` from `appsettings.json` (or env vars / command-line args — `Program.cs`
builds configuration via `Nullref.HireHub.Infrastructure.ConfigurationProviders.ConfigurationExtensions.StandardConfig(args)`,
the same `appsettings.json` → `appsettings.development.json` (Debug only) → command line →
environment variables chain `Reference.DataProvider.DeploymentMigration/Program.cs`
uses in the reference project).

## Logging

Wired to Serilog (`Log.Logger = new LoggerConfiguration().ReadFrom.Configuration(configuration)...`
in `Program.cs`, reading the `"Serilog"` section already present in `appsettings.json`/
`appsettings.development.json` — that section existed but was unused before this pass). The
`ILoggerFactory` passed into `InstallerWorker` is a `Serilog.Extensions.Logging.SerilogLoggerFactory`
wrapping `Log.Logger`, so migration output goes through the same Console (+ File, in the
Development config) sinks as everything else. `MigrateTenantAsync`'s own optional
`loggerFactory` parameter still falls back to a plain `Microsoft.Extensions.Logging.Console`
factory when called without one (e.g. ad hoc from a test) — that fallback is unchanged.
