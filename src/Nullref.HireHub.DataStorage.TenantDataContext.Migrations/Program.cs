using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nullref.EFCore.Extensions;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations;

/// <summary>
/// Standalone console entry point for migrating a single tenant's schema. Reads
/// ConnectionString + TenantId from
/// appsettings/command line/environment. Not normally invoked directly; the master runner
/// (Nullref.HireHub.DataStorage.Migrations) and TenantProvisioningService both call
/// <see cref="InstallerWorker"/> in-process instead. Kept runnable on its own for local/manual
/// single-tenant migration.
/// </summary>
public class Program
{
    public static void Main(string[] args)
    {
        var host = CreateHostBuilder(args).Build();
        var worker = host.Services.GetRequiredService<InstallerWorker>();

        IConfiguration configuration = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
            .AddJsonFile("appsettings.development.json", optional: true, reloadOnChange: true)
            .AddCommandLine(args)
            .AddEnvironmentVariables()
            .Build();

        var allValues = configuration.GetChildren().Select(x => new { x.Key, x.Value }).ToDictionary(x => x.Key, x => x.Value ?? string.Empty);
        worker.Run(allValues);
    }

    public static IHostBuilder CreateHostBuilder(string[] args) =>
        Host.CreateDefaultBuilder(args)
            .ConfigureLogging((_, builder) => builder.AddConsole())
            .ConfigureServices(services =>
            {
                services.AddTransient<InstallerWorker>();
                services.AddScoped<DbContextOptions>(_ => new DbContextOptionsBuilder<TenantMigrationContext>().Options);
                services.AddScoped<TenantContextStartup<Guid>>(_ => new TenantContextStartup<Guid>(null, Guid.Empty));
            });
}
