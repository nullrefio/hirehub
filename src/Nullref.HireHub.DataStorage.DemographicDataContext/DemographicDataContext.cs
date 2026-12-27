using Microsoft.EntityFrameworkCore;
using Nullref.EFCore.Extensions;
using Nullref.HireHub.DataStorage.DemographicDataContext.Entity;
using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.DemographicDataContext;

/// <summary>
/// The demographic-data enclave (TIER0-CHUNK3-SPEC.md, FEATURES.md §8.4). One PostgreSQL SCHEMA
/// per tenant, named "d_{tenantId:N}" - a DIFFERENT schema from that same tenant's own
/// TenantDataContext schema ("t_{tenantId:N}"), on the SAME physical database/connection
/// (DataContextInstaller already shares one ConnectionString across Admin/Tenant; this is a
/// third schema on it, not new infrastructure). Structured identically to TenantDataContext -
/// see that class's own doc comment for the shape this mirrors - specifically SO that a reader
/// who already understands TenantDataContext recognises this immediately, rather than having to
/// learn a second design.
///
/// This is a SEPARATE DbContext, not a second schema bolted onto TenantDataContext, because the
/// segregation FEATURES.md §8.4 asks for needs to be structural: a service that only takes
/// IServiceConfiguration/ServiceBase (i.e. every ordinary recruiting-facing service) has no
/// constructor path to this type at all. Only Services.Core's IDemographicDataService takes it
/// directly, the same way AdminDataContextType is only taken directly by the handful of services
/// that actually need it (ServiceBase.cs's own doc comment).
///
/// Schema-agnostic in the model, same as TenantDataContext (see that class's doc comment for
/// why): no HasDefaultSchema call, generated migrations are schema-unqualified, and resolution
/// happens via the connection (SearchPath during InstallerWorker's migration run, the "d_"-named
/// role plus Postgres's own "$user" search_path default at ordinary runtime).
/// </summary>
public class DemographicDataContext : TenantContextBase<Guid>
{
    public DemographicDataContext(IContextStartup<Guid> startup, DbContextOptions options)
        : base(startup, options)
    {
    }

    public static DemographicDataContext Create(DbContextOptions options, Guid tenantId)
        => new(new TenantContextStartup<Guid>(null, tenantId), options);

    public virtual DbSet<CandidateDemographic> CandidateDemographic { get; protected set; } = null!;

    public virtual DbSet<Migration> __DataMigration { get; protected set; } = null!;

    /// <summary>Postgres schema name for a tenant's demographic enclave. "d_" for
    /// "demographic" - parallel to TenantDataContext.SchemaNameFor's "t_" prefix, same
    /// "schema identifiers can't start with a digit" reasoning.</summary>
    public static string SchemaNameFor(Guid tenantId) => $"d_{tenantId:N}";

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseLazyLoadingProxies(false);
        optionsBuilder.UseSnakeCaseNamingConvention();
        base.OnConfiguring(optionsBuilder);
    }

    protected override void OnModelCreatingFieldDateDefault(ModelPropertyEventArgs e)
        => e.Property.HasDefaultValueSql("CURRENT_TIMESTAMP");

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<string>().UseCollation(DatabaseConstantValues.CollationName);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasCollation(DatabaseConstantValues.CollationName, locale: DatabaseConstantValues.CollationLocale, provider: "icu", deterministic: false);
        modelBuilder.UseCollation(DatabaseConstantValues.CollationName);

        modelBuilder.ApplyIgnoreConfigurations([System.Reflection.Assembly.GetExecutingAssembly()]);
        modelBuilder.ApplyConfigurationsFromAssembly(System.Reflection.Assembly.GetExecutingAssembly());
        base.OnModelCreating(modelBuilder);
    }
}

public static class DemographicDataContextOptionsExtensions
{
    public const string MigrationsAssembly = "Nullref.HireHub.DataStorage.DemographicDataContext.Migrations";

    public static DbContextOptionsBuilder<T> UseHireHubDemographicNpgsql<T>(
        this DbContextOptionsBuilder<T> builder, string connectionString)
        where T : DbContext
        => (DbContextOptionsBuilder<T>)((DbContextOptionsBuilder)builder)
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(MigrationsAssembly))
            .UseSnakeCaseNamingConvention();
}
