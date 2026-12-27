using Microsoft.Extensions.Logging;
using Npgsql;
using Nullref.Common.ModelBases;
using Nullref.HireHub.DataStorage.MigrationBase;
using DemographicDataContextType = Nullref.HireHub.DataStorage.DemographicDataContext.DemographicDataContext;

namespace Nullref.HireHub.DataStorage.DemographicDataContext.Migrations;

using static Nullref.Common.ModelBases.CommonExtensions;

/// <summary>
/// Applies one tenant's demographic-schema migrations, mirroring
/// TenantDataContext.Migrations.InstallerWorker exactly (TIER0-CHUNK3-SPEC.md §9 - this needs
/// the identical treatment, not a simplified clone: schema creation, a same-named scoped role,
/// a collation, and least-privilege grants, all before the EF migrate + scripts + code
/// migrations that InstallerWorker&lt;TDatabase&gt; runs).
/// </summary>
public class InstallerWorker : Nullref.HireHub.DataStorage.MigrationBase.InstallerWorker<DemographicMigrationContext>
{
    public InstallerWorker(ILoggerFactory logger) : base(logger)
    {
    }

    public override void Run(Dictionary<string, string> commands)
    {
        var connectionString = commands[MigrationConsts.KeyConnectionString].ThrowIfNullOrEmpty();
        var builder = new NpgsqlConnectionStringBuilder(connectionString) { IncludeErrorDetail = true };
        var tenantId = commands[MigrationConsts.KeyTenantId].ToGuid();
        var schemaName = DemographicDataContextType.SchemaNameFor(tenantId);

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
