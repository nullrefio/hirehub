using Microsoft.EntityFrameworkCore;
using Npgsql;
using Nullref.EFCore.Extensions;

namespace Nullref.HireHub.DataStorage.MigrationBase;

using static Nullref.Common.ModelBases.CommonExtensions;

/// <summary>
/// Runs embedded ".sql" resource files (named "{AssemblyName}.Scripts.*", one folder per
/// release, plus a "{AssemblyName}.Scripts.Always" folder that reruns every deploy) against the
/// schema, tracking progress in "__data_migration".
/// </summary>
internal static class ScriptRunner
{
    public static void Run(ContextBase context, MigrationSettings settings)
    {
        var files = GetEmbeddedSqlFiles(context.GetType().Assembly).OrderBy(x => x).ToArray();
        if (files.Length == 0) return;

        var allComplete = AllComplete(context, settings);
        var scriptFolder = GetScriptFolder(context);
        var alwaysFolder = $"{scriptFolder}.Always";

        // Always-scripts run every deploy.
        RunFileset(context, settings, files.Where(x => x.StartsWith(alwaysFolder)), true, (ctx, script) => ctx.Database.ExecuteSqlRaw(script), _ => true);

        // The rest run once each, in alpha (release-folder) order.
        if (settings.InitialCreate)
            // Schema/database was just created - mark non-always scripts complete without running
            // them (a brand-new schema doesn't need historical backfill scripts).
            RunFileset(context, settings, files.Where(x => !x.StartsWith(alwaysFolder)), false, (_, _) => { }, key => !allComplete.Contains(key));
        else
            RunFileset(context, settings, files.Where(x => !x.StartsWith(alwaysFolder)), false, (ctx, script) => ctx.Database.ExecuteSqlRaw(script), key => !allComplete.Contains(key));
    }

    private static void RunFileset(ContextBase context, MigrationSettings settings, IEnumerable<string> files, bool runAlways, Action<ContextBase, string> sqlRunner, Func<string, bool> fileCheck)
    {
        var scriptFolder = GetScriptFolder(context);
        foreach (var fileName in files)
        {
            var key = fileName.Replace(scriptFolder + ".", string.Empty);
            if (!fileCheck(key)) continue;

            var startTime = DateTime.UtcNow;
            var script = GetFileContents(context.GetType().Assembly, fileName)!.Replace("[SCHEMA]", @"""" + settings.Schema + @"""");
            var description = GetDescription(script);
            var id = CreateMigration(context, settings, key, description, runAlways);

            try
            {
                sqlRunner(context, script);
                var elapsed = (int)DateTime.UtcNow.Subtract(startTime).TotalMilliseconds;
                UpdateMigration(context, settings, id, elapsed);
            }
            catch (Exception ex)
            {
                var elapsed = (int)DateTime.UtcNow.Subtract(startTime).TotalMilliseconds;
                UpdateMigration(context, settings, id, elapsed, ex.Message);
                throw;
            }
        }
    }

    /// <summary>Names of embedded ".sql" resource files in the given assembly.</summary>
    private static string[] GetEmbeddedSqlFiles(System.Reflection.Assembly assem)
    {
        const string FilePath = ".sql";
        return assem.GetManifestResourceNames().Where(x => x.EndsWith(FilePath)).ToArray();
    }

    /// <summary>Contents of one embedded resource file.</summary>
    private static string? GetFileContents(System.Reflection.Assembly assem, string resourceFileName)
    {
        resourceFileName.ThrowIfArgumentNull();
        var manifestStream = assem.GetManifestResourceStream(resourceFileName);
        if (manifestStream == null) return null;
        using var sr = new StreamReader(manifestStream);
        return sr.ReadToEnd();
    }

    private static string GetScriptFolder(DbContext context) => $"{context.GetType().Assembly.GetName().Name}.Scripts";

    /// <summary>Creates a migration record before the script runs so progress can be tracked.</summary>
    internal static Guid CreateMigration(DbContext context, MigrationSettings settings, string key, string description, bool runAlways)
    {
        var ra = runAlways ? "true" : "false";
        var sql = $""""
            INSERT INTO "{settings.Schema}"."__data_migration" (id, migration_name, elapsed, is_complete, run_always, run_id, description)
            VALUES ('{Guid.NewGuid()}', '{key}', 0, false, {ra}, '{settings.RunId}', @description) RETURNING id;
            """";
        var q = context.Database.SqlQueryRaw<Guid>(sql, new NpgsqlParameter("description", description)).ToList();
        return q.First();
    }

    /// <summary>Marks a migration record complete (or failed) after the script has run.</summary>
    internal static void UpdateMigration(DbContext context, MigrationSettings settings, Guid id, int elapsed, string? error = null)
    {
        var date = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        var isComplete = error == null ? "true" : "false";
        if (error != null) error = error.Replace("'", "''");

        var sql = $""""
            UPDATE "{settings.Schema}"."__data_migration" SET elapsed = {elapsed}, is_complete = {isComplete}, applied_date = '{date}', error = {(error == null ? "NULL" : $"'{error}'")} WHERE id = '{id}'
            """";
        context.Database.SqlQueryRaw<Guid>(sql, []).ToList();
    }

    /// <summary>Migration keys already marked complete and not configured to run every deploy.</summary>
    internal static List<string> AllComplete(DbContext context, MigrationSettings settings)
    {
        var sql = $""""
            SELECT migration_name FROM "{settings.Schema}"."__data_migration" WHERE is_complete = true AND run_always = false
            """";
        return context.Database.SqlQueryRaw<string>(sql, []).ToList();
    }

    /// <summary>The description embedded in a script file, if any ("--DESCRIPTION: ...").</summary>
    private static string GetDescription(string script)
    {
        const string Prefix = "--DESCRIPTION";
        var text = script.Split('\r', '\n').FirstOrDefault(x => x.StartsWith(Prefix))?.Trim();
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var result = text.Replace(Prefix, string.Empty).Trim().Trim(':').Trim()
            .Replace("\r\n", " ")
            .Replace("\r", " ")
            .Replace("\n", " ")
            .Replace("'", "''")
            .Trim();
        return result.Length > 500 ? result[..500] : result;
    }
}
