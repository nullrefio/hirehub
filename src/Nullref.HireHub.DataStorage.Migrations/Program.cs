using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.DataStorage.AdminDataContext;
using Nullref.HireHub.DataStorage.MigrationBase;
using Nullref.HireHub.Infrastructure.ConfigurationProviders;
using Serilog;
using Serilog.Extensions.Logging;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.DataStorage.Migrations;

/// <summary>
/// The master migration runner: (1) apply AdminDataContext.Migrations' InstallerWorker against the fixed "admin"
/// schema, (2) read every row from admin.Tenant, (3) for each tenant, apply
/// TenantDataContext.Migrations' InstallerWorker against that tenant's own schema
/// (TenantDataContext.SchemaNameFor(tenantId)) AND DemographicDataContext.Migrations'
/// InstallerWorker against that tenant's demographic schema
/// (DemographicDataContext.SchemaNameFor(tenantId), TIER0-CHUNK3-SPEC.md) - same Postgres
/// DATABASE, a DIFFERENT SCHEMA per tenant per store ("map schemas, not databases"). There is
/// only ONE database and ONE connection string for the whole run - "admin" vs. "tenant" here
/// refer purely to which schema is targeted, not separate connections/databases. Each
/// InstallerWorker call additionally creates the schema, a same-named role scoped only to it,
/// and grants (see DataStorage.MigrationBase.InstallerWorker) before running EF migrations +
/// embedded scripts + code migrations inside a transaction.
/// </summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var configuration = new ConfigurationBuilder().StandardConfig(args).Build();

        Log.Logger = new LoggerConfiguration()
            .ReadFrom.Configuration(configuration)
            .Enrich.FromLogContext()
            .CreateLogger();

        try
        {
            using var loggerFactory = new SerilogLoggerFactory(Log.Logger, dispose: false);

            var connectionString = configuration["ConnectionString"]
                ?? throw new InvalidOperationException("Missing ConnectionString.");

            var runId = Guid.NewGuid();

            await MigrateAdmin(connectionString, loggerFactory, runId);
            await MigrateAllTenants(connectionString, loggerFactory, runId);

            return 0;
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Migration run failed");
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    public static Task MigrateAdmin(string connectionString, ILoggerFactory loggerFactory, Guid runId)
    {
        return Task.Run(() =>
        {
            Console.WriteLine("Migrating admin schema...");
            var worker = new Nullref.HireHub.DataStorage.AdminDataContext.Migrations.InstallerWorker(loggerFactory);
            worker.Run(new Dictionary<string, string>
            {
                [MigrationConsts.KeyConnectionString] = connectionString,
                [MigrationConsts.KeyRunId] = runId.ToString(),
            });
            Console.WriteLine("Admin schema migrated.");
        });
    }

    public static async Task MigrateAllTenants(string connectionString, ILoggerFactory loggerFactory, Guid runId)
    {
        var adminOptionsBuilder = new DbContextOptionsBuilder<AdminDataContextType>()
            .UseHireHubAdminNpgsql(connectionString);

        await using var adminContext = AdminDataContextType.Create(adminOptionsBuilder.Options);
        var tenants = await adminContext.Tenant.ToListAsync();

        foreach (var tenant in tenants)
        {
            // Independent schemas - either order is fine, but both run, and a failure in one
            // is not swallowed while the other proceeds (TIER0-CHUNK3-SPEC.md §9).
            await MigrateTenant(connectionString, tenant.Id, loggerFactory, runId);
            await MigrateDemographic(connectionString, tenant.Id, loggerFactory, runId);
        }
    }

    /// <summary>Applies one tenant's migrations. Reused directly (not shelled out to a
    /// subprocess) by TenantProvisioningService when a brand-new tenant signs up, and by this
    /// runner's own per-tenant loop above.</summary>
    public static Task MigrateTenant(string connectionString, Guid tenantId, ILoggerFactory? loggerFactory = null, Guid? runId = null)
    {
        return Task.Run(() =>
        {
            using var ownedLoggerFactory = loggerFactory == null ? LoggerFactory.Create(builder => builder.AddConsole()) : null;
            var factory = loggerFactory ?? ownedLoggerFactory!;

            Console.WriteLine($"Migrating tenant {tenantId} (schema {Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext.SchemaNameFor(tenantId)})...");
            var worker = new Nullref.HireHub.DataStorage.TenantDataContext.Migrations.InstallerWorker(factory);
            worker.Run(new Dictionary<string, string>
            {
                [MigrationConsts.KeyConnectionString] = connectionString,
                [MigrationConsts.KeyTenantId] = tenantId.ToString(),
                [MigrationConsts.KeyRunId] = (runId ?? Guid.NewGuid()).ToString(),
            });
            Console.WriteLine($"Tenant {tenantId} migrated.");
        });
    }

    /// <summary>Applies one tenant's DEMOGRAPHIC-schema migrations (TIER0-CHUNK3-SPEC.md §9) -
    /// same shape as MigrateTenant above, a sibling InstallerWorker against a different schema.
    /// Reused directly by TenantProvisioningService and by this runner's own per-tenant loop.</summary>
    public static Task MigrateDemographic(string connectionString, Guid tenantId, ILoggerFactory? loggerFactory = null, Guid? runId = null)
    {
        return Task.Run(() =>
        {
            using var ownedLoggerFactory = loggerFactory == null ? LoggerFactory.Create(builder => builder.AddConsole()) : null;
            var factory = loggerFactory ?? ownedLoggerFactory!;

            Console.WriteLine($"Migrating demographic schema for tenant {tenantId} (schema {Nullref.HireHub.DataStorage.DemographicDataContext.DemographicDataContext.SchemaNameFor(tenantId)})...");
            var worker = new Nullref.HireHub.DataStorage.DemographicDataContext.Migrations.InstallerWorker(factory);
            worker.Run(new Dictionary<string, string>
            {
                [MigrationConsts.KeyConnectionString] = connectionString,
                [MigrationConsts.KeyTenantId] = tenantId.ToString(),
                [MigrationConsts.KeyRunId] = (runId ?? Guid.NewGuid()).ToString(),
            });
            Console.WriteLine($"Demographic schema for tenant {tenantId} migrated.");
        });
    }
}

