using Microsoft.EntityFrameworkCore;
using Nullref.EFCore.Extensions;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.DataStorage.AdminDataContext.Migrations;

/// <summary>
/// The variant of <see cref="AdminDataContextType"/> actually migrated/installed by
/// <see cref="InstallerWorker"/> - overrides OnConfiguring to call the parameterless
/// `UseNpgsql()` (DataStorage.MigrationBase.ContextFactory already supplied the connection
/// string via the options it built) rather than HireHub's own `UseHireHubAdminNpgsql(...)`
/// extension, which would otherwise try to re-apply a second, redundant Npgsql configuration.
/// </summary>
public class AdminMigrationContext : AdminDataContextType
{
    public AdminMigrationContext(IContextStartup startup, DbContextOptions options) : base(startup, options)
    {
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseNpgsql();
        base.OnConfiguring(optionsBuilder);
    }
}
