using Nullref.EFCore.Extensions;

namespace Nullref.HireHub.DataStorage.MigrationBase;

public interface IMigration
{
}

/// <summary>A one-time (or RunAlways) code migration executed against <typeparamref name="TDatabase"/>
/// by <see cref="ManualRunner"/>, tracked in that schema's "__data_migration" table.</summary>
public interface IMigration<TDatabase> : IMigration
    where TDatabase : ContextBase
{
    bool RunAlways { get; }
    string Description { get; }
    void Run(TDatabase context);
}
