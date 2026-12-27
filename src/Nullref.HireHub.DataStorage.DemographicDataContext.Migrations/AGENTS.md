# AGENTS.md

## What this is (Chunk 3, 2026-09-21)

The EF design-time host + real provisioning runner for the demographic schema (`d_{tenantId:N}`),
mirroring `Nullref.HireHub.DataStorage.TenantDataContext.Migrations` exactly — see that project's
own `AGENTS.md` for the real mechanism this uses (`Nullref.HireHub.DataStorage.MigrationBase`'s
`InstallerWorker<TDatabase>`: creates the schema, a same-named least-privilege role, a custom
collation, reconnects as that role, then `Database.Migrate()` + `ScriptRunner` + `ManualRunner`,
all inside transactions). `InstallerWorker.cs` here is `Nullref.HireHub.DataStorage.
MigrationBase.InstallerWorker<DemographicMigrationContext>`, with `User = Schema =
DemographicDataContext.SchemaNameFor(tenantId)`.

`DemographicDataContextFactory.DesignTimeTenantId` deliberately duplicates the same fixed
placeholder Guid (`00000000-0000-0000-0000-000000000001`) that
`TenantDataContextFactory.DesignTimeTenantId` uses, as its own independent literal rather than a
cross-reference — the two `.Migrations` projects are siblings and this avoids giving them a
project dependency on each other for one shared constant.

`DataStorage.Migrations` (the master runner project) references this project and calls
`Program.MigrateDemographic` — see that project's own `AGENTS.md` — and
`TenantProvisioningService.CreateTenantAsync` calls it directly for a brand-new tenant, right
after `MigrateTenant`, so a new tenant gets both schemas provisioned in one call.

## Migrations: not yet generated (open item)

Same as `DemographicDataContext/AGENTS.md` says: `Migrations/` is empty, `dotnet ef` doesn't run
against this repo from this Linux shell, and the initial migration must be generated on the
actual Windows machine. Until that happens, `TenantProvisioningService.CreateTenantAsync`'s
`MigrateDemographic` call will fail for a real tenant creation — this is blocking for the chunk's
definition of done, not a cosmetic gap. See root `AGENTS.md`/`ROADMAP.md` for the current status.
