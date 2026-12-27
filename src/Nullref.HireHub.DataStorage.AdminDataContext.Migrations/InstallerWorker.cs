using Microsoft.Extensions.Logging;
using Npgsql;
using Nullref.Common.ModelBases;
using Nullref.HireHub.DataStorage.MigrationBase;

namespace Nullref.HireHub.DataStorage.AdminDataContext.Migrations;

using static Nullref.Common.ModelBases.CommonExtensions;

/// <summary>
/// Applies AdminDataContext's migrations against the fixed "admin" schema.
/// </summary>
public class InstallerWorker : Nullref.HireHub.DataStorage.MigrationBase.InstallerWorker<AdminMigrationContext>
{
    public const string AdminSchema = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext.AdminSchema;

    public InstallerWorker(ILoggerFactory logger) : base(logger)
    {
    }

    public override void Run(Dictionary<string, string> commands)
    {
        var builder = new NpgsqlConnectionStringBuilder(commands[MigrationConsts.KeyConnectionString].ThrowIfNullOrEmpty());
        var settings = new MigrationSettings
        {
            ConnectionString = commands[MigrationConsts.KeyConnectionString],
            DatabaseName = builder.Database.ThrowIfArgumentNull(),
            User = AdminSchema,
            Schema = AdminSchema,
            RunId = commands.TryGetValue(MigrationConsts.KeyRunId, out var runId) ? runId.ToGuid() : Guid.NewGuid(),
        };
        Run(settings);

        // Tenant-scoped roles (created per tenant by TenantDataContext.Migrations'
        // InstallerWorker) need USAGE on the "admin" schema so UserFederationMiddleware/
        // AuthService can resolve UserMapping -> Tenant before a tenant's own role is even
        // relevant. Only the schema owner can grant it, so it runs here (as the base connection
        // in the connection string, which owns the schema it just created/migrated) rather than
        // from the tenant install step. GRANT is idempotent.
        using var ownerConnection = new NpgsqlConnection(commands[MigrationConsts.KeyConnectionString]);
        ownerConnection.Open();
        using var grantCommand = new NpgsqlCommand($"GRANT USAGE ON SCHEMA \"{AdminSchema}\" TO PUBLIC;", ownerConnection);
        grantCommand.ExecuteNonQuery();
    }
}
