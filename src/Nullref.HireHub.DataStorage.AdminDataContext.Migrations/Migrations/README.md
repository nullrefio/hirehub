# Migrations

The previous `InitialCreate` migration (and its model snapshot) were removed as part of
porting this project onto the `ContextBase` / `Configuration/` pattern
(see AdminDataContext.cs, this project's InstallerWorker/AdminMigrationContext, and
Nullref.HireHub.DataStorage.MigrationBase) — the old migration was generated against the
previous inline `modelBuilder.Entity<T>().ToTable(...)` model and no longer matches the
current one (new `Migration` entity/table, collation setup, Configuration-based mapping).

This sandbox has no .NET SDK / `dotnet ef` available to regenerate it. Once you're on a
machine with the SDK and the `nullref-local` feed configured (see `src/nuget.config`), run
from this project's directory:

```
dotnet tool restore   # if dotnet-ef isn't already installed
dotnet ef migrations add InitialCreate -p . -s .
```

then commit the generated `Migrations/` files. Do the same in
`Nullref.HireHub.DataStorage.TenantDataContext.Migrations` for the tenant schema.
