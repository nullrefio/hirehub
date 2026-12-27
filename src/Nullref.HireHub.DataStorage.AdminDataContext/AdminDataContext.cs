using Microsoft.EntityFrameworkCore;
using Nullref.EFCore.Extensions;
using Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.AdminDataContext;

/// <summary>
/// The global Admin DB - one schema ("admin"), cross-tenant registry data only (Tenant,
/// UserMapping, ApiToken, __data_migration). Derives from
/// <see cref="Nullref.EFCore.Extensions.ContextBase"/> (audit fields, tenant/immutable-entity
/// guards, ApplyIgnoreConfigurations all come from there for free), exposes each table as a
/// `public virtual DbSet&lt;T&gt; X { get; protected set; }` rather than the `Set&lt;T&gt;()`
/// expression-bodied style, and maps every entity via an <see cref="IEntityTypeConfiguration{TEntity}"/>
/// in the sibling Configuration/ folder instead of inline `modelBuilder.Entity&lt;T&gt;()...`
/// calls in OnModelCreating. Physical names are snake_case via EFCore.NamingConventions; CLR
/// names stay PascalCase (northwindtherapy convention, CONVENTIONS.md §11).
/// </summary>
public class AdminDataContext : ContextBase
{
    public AdminDataContext(IContextStartup startup, DbContextOptions options)
        : base(startup, options)
    {
    }

    /// <summary>Convenience factory for call sites that don't need a custom <see cref="IContextStartup"/>
    /// (the overwhelming majority - request-scoped DI, tests, design-time tooling). Provided as a
    /// small static helper any caller can use directly.</summary>
    public static AdminDataContext Create(DbContextOptions options)
        => new(new ContextStartup(null), options);

    public virtual DbSet<Tenant> Tenant { get; protected set; } = null!;

    public virtual DbSet<UserMapping> UserMapping { get; protected set; } = null!;

    public virtual DbSet<ApiToken> ApiToken { get; protected set; } = null!;

    public virtual DbSet<Migration> __DataMigration { get; protected set; } = null!;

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

    /// <summary>Fixed Postgres schema for the Admin database - see DataStorage.MigrationBase's
    /// InstallerWorker, which creates both the schema and a same-named role scoped to it.</summary>
    public const string AdminSchema = "admin";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(AdminSchema);

        modelBuilder.HasCollation(DatabaseConstantValues.CollationName, locale: DatabaseConstantValues.CollationLocale, provider: "icu", deterministic: false);
        modelBuilder.UseCollation(DatabaseConstantValues.CollationName);

        modelBuilder.ApplyIgnoreConfigurations([System.Reflection.Assembly.GetExecutingAssembly()]);
        modelBuilder.ApplyConfigurationsFromAssembly(System.Reflection.Assembly.GetExecutingAssembly());
        base.OnModelCreating(modelBuilder);
    }
}

public static class AdminDataContextOptionsExtensions
{
    public const string MigrationsAssembly = "Nullref.HireHub.DataStorage.AdminDataContext.Migrations";

    public static DbContextOptionsBuilder<T> UseHireHubAdminNpgsql<T>(
        this DbContextOptionsBuilder<T> builder, string connectionString)
        where T : DbContext
        => (DbContextOptionsBuilder<T>)((DbContextOptionsBuilder)builder)
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(MigrationsAssembly))
            .UseSnakeCaseNamingConvention();
}
