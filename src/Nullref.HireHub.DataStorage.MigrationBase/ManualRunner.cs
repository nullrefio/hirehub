using Nullref.EFCore.Extensions;

namespace Nullref.HireHub.DataStorage.MigrationBase;

/// <summary>
/// Runs every <see cref="IMigration{TDatabase}"/> found in the current schema's assembly that
/// hasn't already completed (tracked in "__data_migration", same table ScriptRunner uses).
/// </summary>
internal static class ManualRunner
{
    public static void Run<TDatabase>(TDatabase context, MigrationSettings settings)
        where TDatabase : ContextBase
    {
        var allMigrations = context.GetType().Assembly.GetTypes()
            .Where(x => x.IsAssignableTo(typeof(IMigration)) && !x.IsAbstract && !x.IsInterface)
            .ToArray();

        var allComplete = ScriptRunner.AllComplete(context, settings);
        foreach (var type in allMigrations)
        {
            var key = type.Name;
            if (!allComplete.Contains(key))
            {
                var item = (IMigration<TDatabase>)Activator.CreateInstance(type)!;
                var startTime = DateTime.UtcNow;
                var id = ScriptRunner.CreateMigration(context, settings, key, item.Description, item.RunAlways);
                try
                {
                    item.Run(context);
                    var elapsed = (int)DateTime.UtcNow.Subtract(startTime).TotalMilliseconds;
                    ScriptRunner.UpdateMigration(context, settings, id, elapsed);
                }
                catch (Exception ex)
                {
                    var elapsed = (int)DateTime.UtcNow.Subtract(startTime).TotalMilliseconds;
                    ScriptRunner.UpdateMigration(context, settings, id, elapsed, ex.Message);
                    throw;
                }
            }
        }
    }
}
