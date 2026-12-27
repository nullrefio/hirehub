using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Nullref.EFCore.Extensions;

namespace Nullref.HireHub.DataStorage.DemographicDataContext.Migrations;

/// <summary>
/// EF design-time host for the demographic enclave. Mirrors TenantDataContextFactory exactly,
/// including reusing the SAME fixed placeholder tenant id it uses - the DemographicDataContext
/// model is schema-agnostic (no HasDefaultSchema, same as TenantDataContext), so the generated
/// migration's DDL has no schema qualifier and the placeholder id's actual value doesn't matter
/// - it only exists to satisfy TenantContextStartup's constructor at design time. Builds
/// <see cref="DemographicMigrationContext"/> (not the plain <see cref="DemographicDataContext"/>)
/// so generated migrations/snapshot are stamped with the same DbContext type InstallerWorker
/// actually runs migrations against at runtime - EF's MigrationsAssembly filters migrations by
/// exact DbContext type match, so a mismatch here silently makes InstallerWorker.Run() find and
/// apply zero migrations.
/// </summary>
public class DemographicDataContextFactory : IDesignTimeDbContextFactory<DemographicMigrationContext>
{
    // Same fixed placeholder id TenantDataContextFactory uses - its value is irrelevant to the
    // generated DDL (see class doc comment above), so there's no reason for the two placeholders
    // to differ. Declared independently rather than referenced from that project to avoid a
    // cross-project dependency between two sibling Migrations projects that otherwise have
    // nothing to do with each other.
    public static readonly Guid DesignTimeTenantId = Guid.Parse("00000000-0000-0000-0000-000000000001");

    public DemographicMigrationContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<DemographicMigrationContext>()
            .UseHireHubDemographicNpgsql("Host=localhost;Database=hirehub_tenant;Username=postgres;Password=postgres");

        return new DemographicMigrationContext(new TenantContextStartup<Guid>(null, DesignTimeTenantId), optionsBuilder.Options);
    }
}

