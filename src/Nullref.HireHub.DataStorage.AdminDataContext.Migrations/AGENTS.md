# Nullref.HireHub.DataStorage.AdminDataContext.Migrations

EF Core design-time host for the Admin DB — the `dotnet ef` target project for AdminDataContext.

## What's here

- `AdminDataContextFactory.cs` — `IDesignTimeDbContextFactory<AdminDataContext>`, so `dotnet ef
  migrations add <Name>` works from this directory without a running app/DI container. The
  connection string here is design-time only (schema generation) — the real runtime connection
  comes from RestApi's `appsettings.json` via `AddHireHubDataContexts`.
- `Migrations/` — the generated `InitialCreate` migration (Tenant, UserMapping tables).

## Commands

```
cd Nullref.HireHub.DataStorage.AdminDataContext.Migrations
dotnet ef migrations add <Name>
dotnet ef database update   # or use Nullref.HireHub.DataStorage.Migrations (the runner) instead
```

`AdminDataContextOptionsExtensions.MigrationsAssembly` (in the AdminDataContext project) points
`UseNpgsql`'s migrations assembly at THIS project, which is why `dotnet ef` must be run from
here (or with `--project`/`--startup-project` pointed here) rather than from AdminDataContext
itself — EF's tooling requires the migrations assembly and the target project to match.

**Environment note (2026-09-26):** `dotnet ef` cannot be run by any Claude session against this
repo, period — not from a Linux dev-VM (the reinstalled SDK resolves a Windows-generated
`obj/project.assets.json` and a Windows-only fallback package folder it can't see), and not via
computer-use/GUI automation on the Windows host either: terminal and IDE applications
(Terminal, PowerShell, Visual Studio, VS Code) are only grantable in view+click mode (no
typing/keys) by design, specifically to prevent an agent from driving a shell that way. A human
at the keyboard on Windows is required for any actual `dotnet ef migrations add`/`database
update` invocation. `dotnet build`/`dotnet test`/`dotnet run` all work fine from the Linux
dev-VM once the SDK is installed (see `src/AGENTS.md`) — it's specifically the `dotnet ef`
design-time tooling that's blocked.

## Migration file conventions

> **Correction (2026-09-26):** the "customized style" this section used to describe (file-scoped
> namespaces, no separate `.Designer.cs`) was never actually followed by any migration in this
> repo — confirmed by inspecting every existing migration file in this project and in
> `TenantDataContext.Migrations`/`DemographicDataContext.Migrations`, all of which use plain
> braced namespaces and a separate `.Designer.cs`, i.e. unmodified `dotnet ef migrations add`
> output. This doc's own `InitialCreate` matched that real convention, not the text below. Treat
> the two bullets below as **stale/incorrect** — do not hand-edit new migrations to match them.
> The real, actually-followed convention is: **do not customize generated migration output at
> all.** Left here struck through rather than deleted, per this repo's practice of marking
> corrections rather than silently rewriting docs.

~~Generated migration files in this project follow a customized style (deviating from the EF
Core default `dotnet ef migrations add` output) — apply the same conventions when hand-editing
or regenerating migrations:~~

~~- Use file-scoped namespaces (`namespace X;` instead of `namespace X { ... }`).~~
~~- No separate `.Designer.cs` file — the `[DbContext(typeof(AdminMigrationContext))]` and
  `[Migration("...")]` attributes are placed directly on the main migration `partial class`
  instead of on a generated designer class.~~

## RESOLVED BUG (found 2026-09-26, fixed same day): `[Indexed(isUnique: true)]` silently ignored

**Symptom:** `Database.Migrate()` threw `PendingModelChangesWarning` ("The model for context
'AdminMigrationContext' has pending changes...") the moment Chunk 35 (2026-09-26) tried to apply
`InitialCreate` to a real Postgres for the first time ever — this had never been caught before
because no prior session had ever run a real `Database.Migrate()` against Admin.

**Root cause, actually confirmed (not the `[PrimaryKeyExtended]` theory floated earlier that
day — that turned out not to be it):** `Nullref.EFCore.Extensions` `2026.922.700` (pinned in
`src/Directory.Packages.props`) stopped honoring `isUnique: true` on its own `[Indexed(...)]`
attribute. Confirmed by generating a throwaway `dotnet ef migrations add` diff on Windows: EF
proposed dropping uniqueness from exactly three indexes whose source attributes still say
`isUnique: true` — `Tenant.Name`, `Tenant.Slug` (`[Indexed(name: "TenantSlug", ...,
isUnique: true)]`), and `UserMapping.Email` (`[Indexed(name: "UserMappingEmail", ...,
isUnique: true)]`) — and nothing else. Non-unique `[Indexed]` attributes (e.g.
`UserMapping.TenantId`) were unaffected, isolating the regression specifically to the
`isUnique: true` code path of that attribute/convention. This is a real bug in
`Nullref.EFCore.Extensions` itself, not something HireHub's own model changed — **flag it to
whoever maintains that package.** Losing these two constraints for real would have been a
correctness regression, not cosmetic: `Tenant.Slug` is the public URL identifier
`PublicTenantResolutionMiddleware` resolves requests by, and `UserMapping.Email` is the
JWT-email → tenant lookup key `UserFederationMiddleware` depends on.

**The fix:** rather than regenerating `InitialCreate` (which would have baked the package's
buggy non-unique output into the schema), declared the three indexes explicitly via Fluent API
in the existing `IEntityTypeConfiguration<T>` classes, which take precedence over the (broken)
attribute convention regardless of the package bug:
- `TenantConfiguration.cs`: `builder.HasIndex(x => x.Name).IsUnique();` and
  `builder.HasIndex(x => x.Slug).IsUnique();`
- `UserMappingConfiguration.cs`: `builder.HasIndex(x => x.Email).IsUnique();`

No migration was needed at all — `AdminMigrationContextModelSnapshot.cs` needed no change either
(reverted to its original, already-correct state), because with the Fluent API override the live
model once again exactly matches what `InitialCreate` already produced. **Verified**, with zero
live database connection required: `context.Database.HasPendingModelChanges()` (EF Core 10's
in-memory compiled-model-vs-snapshot comparison — the same check `Database.Migrate()` runs
internally before throwing `PendingModelChangesWarning`) returned `false` from a throwaway
console harness referencing this project, confirmed with no Postgres process even running on
the VM at the time. `dotnet build` of `AdminDataContext` and this project both clean, 0 errors.

**Not yet done:** an end-to-end check against a real live Postgres (belt-and-suspenders on top
of the in-memory proof above) — worth doing whenever this project is next near a real Postgres
instance (e.g. alongside a future Tenant/Demographic verification pass), but not blocking; the
in-memory check above is the same mechanism `Database.Migrate()` itself uses to decide whether
to throw, so it's conclusive on its own for this specific bug.


## Chunk 45 — `20260929170000_AddApiToken` (2026-09-29)

Creates `admin.api_token` (+ `ix_api_token_tenant_id`, unique `ix_api_token_token_hash`,
`IX_ApiToken_Id`). Generated with `dotnet ef migrations add AddApiToken` (dotnet-ef 10.0.12) and then
reformatted to this project's convention (file-scoped namespace, `[DbContext]`/`[Migration]` on the
class, no Designer file, no `Down`, UTF-8 BOM, CRLF) and renamed to the fixed timestamp; the
snapshot was regenerated by the same command (pure additions). `dotnet ef migrations
has-pending-model-changes` reports no pending changes and `dotnet ef migrations script` produces the
expected DDL; it has NOT been run against a real Postgres. Existing environments get the table by
running the Admin migrations runner (`DataStorage.Migrations`).

## Chunk 46b — `20260930100100_AddApiTokenIntegrationClient` (2026-09-30)

Adds `admin.api_token.integration_client_id uuid NULL`. Generated with `dotnet ef migrations add AddApiTokenIntegrationClient` (dotnet-ef 10.0.12
installed with `dotnet tool install --tool-path /tmp/efbin dotnet-ef --version 10.0.12`; the design-time factory needs no database) and then
reformatted exactly like `AddApiToken`: file-scoped namespace, `[DbContext]`/`[Migration]` on the class, Designer file deleted, every
`/// <inheritdoc />` and the `Down` method removed, UTF-8 BOM and CRLF, renamed to a fixed timestamp. The snapshot was regenerated by EF (the
only change is the new property). Verified: `dotnet ef migrations has-pending-model-changes` reports none; `dotnet ef migrations script
20260929170000_AddApiToken` prints only `ALTER TABLE admin.api_token ADD integration_client_id uuid;` plus the history insert. NOT run
against a real Postgres.
