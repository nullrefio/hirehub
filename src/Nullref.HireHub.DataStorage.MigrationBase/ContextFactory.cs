using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Nullref.EFCore.Extensions;

namespace Nullref.HireHub.DataStorage.MigrationBase;

using static Nullref.Common.ModelBases.CommonExtensions;

/// <summary>
/// Builds a <typeparamref name="TDatabase"/> instance against a given connection string, wiring
/// up either a plain <see cref="ContextStartup"/> (Admin/non-tenant context) or a
/// <see cref="TenantContextStartup{T}"/> (tenant-scoped context, one PostgreSQL SCHEMA per
/// tenant) depending on whether a tenant id was supplied. 
/// </summary>
internal class ContextFactory<TDatabase>(string connectionString) : IDesignTimeDbContextFactory<TDatabase>
    where TDatabase : ContextBase
{
    private string ConnectionString { get; set; } = connectionString;

    public TDatabase CreateDbContext(string[] args)
    {
        throw new NotImplementedException();
    }

    public TDatabase CreateDbContext(Guid tenantId)
    {
        // If the connection string was set on the command line then use it, otherwise pull it
        // from the config file.
        if (string.IsNullOrEmpty(ConnectionString))
        {
            var builder = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: true);

            if (File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "appsettings.development.json")))
            {
                builder = builder.AddJsonFile("appsettings.development.json");
            }

            var configuration = builder.Build();
            ConnectionString = configuration[MigrationConsts.KeyConnectionString].ThrowIfArgumentNull(MigrationConsts.KeyConnectionString);
        }

        var optionsBuilder = new DbContextOptionsBuilder<TDatabase>();
        optionsBuilder.UseNpgsql(ConnectionString, options =>
        {
            options.CommandTimeout(60 * 60 * 4); // 4 hours
            options.MigrationsAssembly(typeof(TDatabase).Assembly.GetName().Name);
        });

        if (tenantId == Guid.Empty)
            return (TDatabase)Activator.CreateInstance(typeof(TDatabase), [new ContextStartup(null!), optionsBuilder.Options])!.ThrowIfArgumentNull("CreateDbContext");
        else
            return (TDatabase)Activator.CreateInstance(typeof(TDatabase), [new TenantContextStartup<Guid>(null!, tenantId), optionsBuilder.Options])!.ThrowIfArgumentNull("CreateDbContext");
    }
}
