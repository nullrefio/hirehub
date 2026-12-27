using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Nullref.EFCore.Extensions;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.DataStorage.AdminDataContext.Migrations;

/// <summary>
/// EF design-time host for the Admin DB. `dotnet ef migrations add X -p . -s .` targets this
/// project. The connection string here is design-time only (schema generation); the real
/// runtime connection comes from RestApi's appsettings via DI (CONVENTIONS.md §1). Builds
/// <see cref="AdminMigrationContext"/> (not the plain <see cref="AdminDataContextType"/>) so
/// generated migrations/snapshot are stamped with the same DbContext type InstallerWorker
/// actually runs migrations against at runtime - EF's MigrationsAssembly filters migrations by
/// exact DbContext type match, so a mismatch here silently makes InstallerWorker.Run() find and
/// apply zero migrations.
/// </summary>
public class AdminDataContextFactory : IDesignTimeDbContextFactory<AdminMigrationContext>
{
    public AdminMigrationContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<AdminMigrationContext>()
            .UseHireHubAdminNpgsql("Host=localhost;Database=hirehub_admin;Username=postgres;Password=postgres");

        return new AdminMigrationContext(new ContextStartup(null), optionsBuilder.Options);
    }
}

