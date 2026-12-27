using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Nullref.Common.ModelBases.Models;
using Nullref.EFCore.Extensions;
using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.MigrationBase;

using static Nullref.Common.ModelBases.CommonExtensions;

/// <summary>
/// Base migration installer for a single <typeparamref name="TDatabase"/> (Admin, or one
/// tenant's TenantDataContext).
/// Creates the target SCHEMA (not a new database — HireHub is one Postgres database per
/// environment, schema-per-tenant), a matching ROLE scoped to that schema, applies EF Core
/// migrations, runs embedded SQL scripts (<see cref="ScriptRunner"/>) and one-time code
/// migrations (<see cref="ManualRunner"/>), all inside a transaction.
/// </summary>
public abstract class InstallerWorker<TDatabase>
    where TDatabase : ContextBase
{
    private readonly ILogger _logger;

    protected InstallerWorker(ILoggerFactory logger)
    {
        _logger = logger.CreateLogger(GetType().Name);
    }

    /// <summary>Entry point used by the migration runner (Program.cs) — subclasses map the raw
    /// command bag (connection string, tenant id, run id) onto a concrete <see cref="MigrationSettings"/>
    /// (schema/user names) and delegate to <see cref="Run(MigrationSettings)"/>.</summary>
    public abstract void Run(Dictionary<string, string> commands);

    public virtual void Run(MigrationSettings settings)
    {
        settings.ThrowIfArgumentNull();

        using var _ = _logger.BeginScope(new Dictionary<string, object> { ["Schema"] = settings.Schema });

        try
        {
            // https://www.thereformedprogrammer.net/handling-entity-framework-core-database-migrations-in-production-part-2/
            _logger.LogInformation("Migration starting");

            var databaseFactory = new ContextFactory<TDatabase>(settings.ConnectionString);
            var builder = new NpgsqlConnectionStringBuilder(settings.ConnectionString);
            var password = builder.Password.ThrowIfArgumentNull();

            var context = databaseFactory.CreateDbContext(settings.TenantId);

            // Schema doesn't exist yet -> this is the initial create for this schema.
            settings.InitialCreate = context.Database.SqlQueryRaw<int>($"SELECT count(schema_name) FROM information_schema.schemata WHERE schema_name = '{settings.Schema}';").ToList().First() == 0;

            context.Database.ExecuteSqlRaw($"CREATE SCHEMA IF NOT EXISTS \"{settings.Schema}\";");

            try
            {
                context.Database.ExecuteSqlRaw($"CREATE COLLATION \"{settings.Schema}\".{DatabaseConstantValues.CollationName} (provider = icu, locale = '{DatabaseConstantValues.CollationLocale}', deterministic = false);");
            }
            catch (PostgresException ex) when (ex.SqlState == "42710")
            {
                // Collation already exists - nothing to do.
            }

            try
            {
                context.Database.ExecuteSqlRaw($"CREATE ROLE \"{settings.User}\" WITH LOGIN PASSWORD '{password}';");
            }
            catch (PostgresException ex) when (ex.SqlState == "42710")
            {
                // Role exists, update password.
                _logger.LogInformation("Role {User} already exists. Updating password.", settings.User);
                context.Database.ExecuteSqlRaw($"ALTER ROLE \"{settings.User}\" WITH LOGIN PASSWORD '{password}';");
            }

            // Grant the schema-scoped role only what it needs - defense in depth, one tenant's
            // role can never see another tenant's schema.
            context.Database.ExecuteSqlRaw($"GRANT CONNECT ON DATABASE \"{settings.DatabaseName}\" TO \"{settings.User}\";");
            context.Database.ExecuteSqlRaw($"GRANT USAGE ON SCHEMA \"{settings.Schema}\" TO \"{settings.User}\";");
            context.Database.ExecuteSqlRaw($"GRANT CREATE ON SCHEMA \"{settings.Schema}\" TO \"{settings.User}\";");
            context.Database.ExecuteSqlRaw($"GRANT ALL PRIVILEGES ON ALL TABLES IN SCHEMA \"{settings.Schema}\" TO \"{settings.User}\";");
            context.Database.ExecuteSqlRaw($"GRANT ALL PRIVILEGES ON ALL SEQUENCES IN SCHEMA \"{settings.Schema}\" TO \"{settings.User}\";");
            context.Database.ExecuteSqlRaw($"ALTER DEFAULT PRIVILEGES IN SCHEMA \"{settings.Schema}\" GRANT ALL PRIVILEGES ON TABLES TO \"{settings.User}\";");
            context.Database.ExecuteSqlRaw($"ALTER DEFAULT PRIVILEGES IN SCHEMA \"{settings.Schema}\" GRANT ALL PRIVILEGES ON SEQUENCES TO \"{settings.User}\";");

            // Reconnect as the schema-scoped role for the actual migrate/seed/script work.
            // SearchPath explicitly includes the schema (generated migrations are unqualified -
            // TenantDataContext/DemographicDataContext never call HasDefaultSchema, same as
            // the reference project's TenantDataContext - so this connection-level SearchPath is what
            // routes them, not anything baked into the model or the migration file) plus
            // "public" for anything that lives there (extensions, shared functions).
            builder = new NpgsqlConnectionStringBuilder(settings.ConnectionString) { Username = settings.User, SearchPath = settings.Schema + ",public" };
            var factory = new ContextFactory<TDatabase>(builder.ToString());
            context = factory.CreateDbContext(settings.TenantId);

            var connection = context.Database.GetDbConnection() as NpgsqlConnection;
            connection!.Open();
            connection.ReloadTypes();
            connection.Close();

            context.Database.Migrate();
            using (context.Database.BeginTransaction())
            {
                context.EnsureSeedData();
                ScriptRunner.Run(context, settings);
                context.Database.CommitTransaction();
            }
            if (settings.TenantId != Guid.Empty)
            {
                using (context.Database.BeginTransaction())
                {
                    ManualRunner.Run(context, settings);
                    context.Database.CommitTransaction();
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error");
            throw;
        }
    }
}

public class MigrationSettings : AbstractValidatableModel
{
    [Required]
    public string ConnectionString { get; set; } = string.Empty;
    [Required]
    public string DatabaseName { get; set; } = string.Empty;
    [Required]
    public string User { get; set; } = string.Empty;
    [Required]
    public string Schema { get; set; } = string.Empty;
    public Guid TenantId { get; set; } = Guid.Empty;
    public Guid RunId { get; set; } = Guid.NewGuid();
    public bool InitialCreate { get; set; }
}
