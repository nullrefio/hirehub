using Microsoft.Extensions.Logging;
using Npgsql;
using Nullref.Common.ModelBases;
using Nullref.HireHub.DataStorage.MigrationBase;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations;

using static Nullref.Common.ModelBases.CommonExtensions;

/// <summary>
/// Applies one tenant's TenantDataContext migrations against that tenant's own Postgres SCHEMA
/// (SAME database as every other tenant and as the admin schema - "map schemas, not databases").
/// Schema and role
/// are both named <see cref="TenantDataContextType.SchemaNameFor"/> for the given tenant id.
/// </summary>
public class InstallerWorker : Nullref.HireHub.DataStorage.MigrationBase.InstallerWorker<TenantMigrationContext>
{
    public InstallerWorker(ILoggerFactory logger) : base(logger)
    {
    }

    public override void Run(Dictionary<string, string> commands)
    {
        var connectionString = commands[MigrationConsts.KeyConnectionString].ThrowIfNullOrEmpty();
        var builder = new NpgsqlConnectionStringBuilder(connectionString) { IncludeErrorDetail = true };
        var tenantId = commands[MigrationConsts.KeyTenantId].ToGuid();
        var schemaName = TenantDataContextType.SchemaNameFor(tenantId);

        var settings = new MigrationSettings
        {
            ConnectionString = connectionString,
            DatabaseName = builder.Database.ThrowIfArgumentNull(),
            User = schemaName,
            Schema = schemaName,
            TenantId = tenantId,
            RunId = commands.TryGetValue(MigrationConsts.KeyRunId, out var runId) ? runId.ToGuid() : Guid.NewGuid(),
        };
        Run(settings);
    }
}
