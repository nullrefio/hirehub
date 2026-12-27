using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Nullref.EFCore.Extensions;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations;

/// <summary>
/// EF design-time host for the Tenant DB. `dotnet ef migrations add` needs one concrete
/// DbContext instance, and TenantContextStartup needs *some* tenant id, so this uses a fixed
/// placeholder (<see cref="DesignTimeTenantId"/>) — but unlike an earlier version of this
/// project, that id no longer ends up baked into the generated migration: TenantDataContext's
/// model is schema-agnostic (no HasDefaultSchema call, see that class's doc comment — the
/// the reference TenantDataContext pattern, copied wholesale), so `CreateTable` etc. come out with
/// no schema qualifier at all, and the placeholder id here is just "any valid Guid to satisfy
/// the constructor" — its value is otherwise irrelevant to what gets generated. Builds
/// <see cref="TenantMigrationContext"/> (not the plain <see cref="TenantDataContext"/>) so
/// generated migrations/snapshot are stamped with the same DbContext type InstallerWorker
/// actually runs migrations against at runtime - EF's MigrationsAssembly filters migrations by
/// exact DbContext type match, so a mismatch here silently makes InstallerWorker.Run() find and
/// apply zero migrations.
/// </summary>
public class TenantDataContextFactory : IDesignTimeDbContextFactory<TenantMigrationContext>
{
    public static readonly Guid DesignTimeTenantId = Guid.Parse("00000000-0000-0000-0000-000000000001");

    public TenantMigrationContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<TenantMigrationContext>()
            .UseHireHubTenantNpgsql("Host=localhost;Database=hirehub_tenant;Username=postgres;Password=postgres");

        return new TenantMigrationContext(new TenantContextStartup<Guid>(null, DesignTimeTenantId), optionsBuilder.Options);
    }
}

