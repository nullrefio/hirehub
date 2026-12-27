using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nullref.EFCore.Extensions;

namespace Nullref.HireHub.DataStorage.AdminDataContext.Migrations;

/// <summary>
/// Standalone console entry point for migrating just the Admin DB. Not normally invoked
/// directly; the master runner
/// (Nullref.HireHub.DataStorage.Migrations) calls <see cref="InstallerWorker"/> in-process for
/// the admin step, then loops tenants through TenantDataContext.Migrations' InstallerWorker.
/// This project stays runnable on its own for local/manual admin-only migration.
/// </summary>
public class Program
{
    public static void Main(string[] args)
    {
        /*
            Example connection string in appsettings.json:
            "ConnectionString": "Host=localhost;Database=hirehub;Username=hirehub_service;Password=..."

            Or on the command line:
            --ConnectionString="Host=localhost;Database=hirehub;Username=hirehub_service;Password=..."
        */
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
                services.AddScoped<DbContextOptions>(_ => new DbContextOptionsBuilder<AdminMigrationContext>().Options);
                services.AddScoped<IContextStartup>(_ => new ContextStartup(null));
            });
}
