using Microsoft.EntityFrameworkCore;
using Nullref.EFCore.Extensions;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations;

public class TenantMigrationContext : TenantDataContext
{
    public TenantMigrationContext(TenantContextStartup<Guid> startup, DbContextOptions options) : base(startup, options)
    {
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseNpgsql(x => x.MigrationsHistoryTable("__ef_tenant_migration"));
        base.OnConfiguring(optionsBuilder);
    }
}
