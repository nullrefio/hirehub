using Microsoft.EntityFrameworkCore;
using Nullref.EFCore.Extensions;

namespace Nullref.HireHub.DataStorage.DemographicDataContext.Migrations;

/// <summary>Mirrors TenantMigrationContext - exists only to give the demographic schema its own
/// EF migrations-history table name ("__ef_demographic_migration"), distinct from the tenant
/// schema's "__ef_tenant_migration" even though EF's default is the same string for both, so the
/// two migration histories never collide.</summary>
public class DemographicMigrationContext : DemographicDataContext
{
    public DemographicMigrationContext(TenantContextStartup<Guid> startup, DbContextOptions options) : base(startup, options)
    {
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseNpgsql(x => x.MigrationsHistoryTable("__ef_demographic_migration"));
        base.OnConfiguring(optionsBuilder);
    }
}
