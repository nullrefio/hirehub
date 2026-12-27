using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;

/// <summary>
/// Keeps a pipeline's persisted StageTransition rows coherent with its stages. Nothing here saves: the caller's SaveChanges commits
/// the rows together with whatever stage change caused them.
///
/// There is no marker telling a derived row from a tenant-authored one, so a stage edit only touches what it changes: rows for
/// default pairs that newly appear are added, rows for default pairs that disappear are removed (only when they carry no rules or
/// effects), and everything else, including a default the tenant deleted or renamed, is left alone.
/// </summary>
public static class PipelineTransitionMaintenance
{
    public static TenantDataContext.Entity.StageTransition ToEntity(Guid pipelineId, DefaultTransition transition)
    {
        var entity = new TenantDataContext.Entity.StageTransition
        {
            PipelineId = pipelineId,
            FromStageId = transition.FromStageId,
            ToStageId = transition.ToStageId,
            Name = transition.Name,
            IsActive = true,
        };

        // Chunk 54a: hiring creates the placement record. The effect needs no configuration.
        if (transition.CreatesAssignment)
            entity.Effects.Add(new TenantDataContext.Entity.TransitionEffect { EffectKind = EffectKindConstants.CreateAssignment, Config = new TenantDataContext.Entity.TransitionEffectConfig(), Ordinal = 0 });

        // Chunk 58a: sending the candidate to the client records the submittal. The effect needs no configuration; the move dialog supplies the contact, note and rates per move.
        if (transition.CreatesSubmittal)
            entity.Effects.Add(new TenantDataContext.Entity.TransitionEffect { EffectKind = EffectKindConstants.CreateSubmittal, Config = new TenantDataContext.Entity.TransitionEffectConfig(), Ordinal = 0 });

        return entity;
    }

    /// <summary>True when the row carries nothing a tenant authored: no rules, and no effects other than the CreateAssignment / CreateSubmittal ones the defaults add. Only such a row may be removed when its default pair disappears.</summary>
    private static bool IsPlainDefault(TenantDataContext.Entity.StageTransition row)
        => row.Rules.Count == 0 && row.Effects.All(x => x.EffectKind is EffectKindConstants.CreateAssignment or EffectKindConstants.CreateSubmittal);

    /// <summary>True when the two default sets contain the same from/to pairs (names are not compared).</summary>
    public static bool SamePairs(IReadOnlyList<DefaultTransition> a, IReadOnlyList<DefaultTransition> b)
        => a.Select(Key).ToHashSet().SetEquals(b.Select(Key));

    /// <summary>Applies a stage change (defaults before it, defaults after it) to the pipeline's rows. A pipeline with no rows yet
    /// gets the whole of <paramref name="after"/>, which turns its on-the-fly defaults into persisted ones.</summary>
    public static async Task Sync(TenantDataContextType tenantContext, Guid pipelineId, IReadOnlyList<DefaultTransition> before, IReadOnlyList<DefaultTransition> after)
    {
        var rows = await tenantContext.StageTransition
            .Include(x => x.Rules)
            .Include(x => x.Effects)
            .Where(x => x.PipelineId == pipelineId)
            .ToListAsync();

        if (rows.Count == 0)
        {
            foreach (var transition in after)
                tenantContext.StageTransition.Add(ToEntity(pipelineId, transition));
            return;
        }

        var beforeByKey = before.ToDictionary(Key);
        var afterByKey = after.ToDictionary(Key);
        var beforeKeys = beforeByKey.Keys.ToHashSet();
        var afterKeys = afterByKey.Keys.ToHashSet();

        foreach (var row in rows)
        {
            var key = (row.FromStageId, row.ToStageId);

            if (beforeKeys.Contains(key) && !afterKeys.Contains(key) && IsPlainDefault(row))
            {
                // Effects first: every foreign key is Restrict, so nothing cascades.
                tenantContext.TransitionEffect.RemoveRange(row.Effects);
                tenantContext.StageTransition.Remove(row);
                continue;
            }

            // Same pair, but the label a stage reorder/kind change would derive for it changed (e.g. Fast-track becoming Advance):
            // rename it too, as long as the tenant never renamed it away from the old default label.
            if (beforeByKey.TryGetValue(key, out var beforeTransition) && afterByKey.TryGetValue(key, out var afterTransition)
                && row.Name == beforeTransition.Name && afterTransition.Name != beforeTransition.Name)
            {
                row.Name = afterTransition.Name;
            }
        }

        var existing = rows.Select(x => (x.FromStageId, x.ToStageId)).ToHashSet();
        foreach (var transition in after)
        {
            var key = Key(transition);
            if (!beforeKeys.Contains(key) && !existing.Contains(key))
                tenantContext.StageTransition.Add(ToEntity(pipelineId, transition));
        }
    }

    /// <summary>Persists the pipeline's default set when it has no rows at all, so a first hand-made transition does not turn a
    /// pipeline that allowed every default move into one that allows only that move. Returns true when it added rows.</summary>
    public static async Task<bool> MaterialiseIfEmpty(TenantDataContextType tenantContext, Guid pipelineId)
    {
        if (await tenantContext.StageTransition.AnyAsync(x => x.PipelineId == pipelineId))
            return false;

        var stages = await tenantContext.PipelineStage.AsNoTracking().Where(x => x.PipelineId == pipelineId).ToListAsync();
        var defaults = PipelineTransitionDefaults.Build(stages);
        foreach (var transition in defaults)
            tenantContext.StageTransition.Add(ToEntity(pipelineId, transition));

        return defaults.Count > 0;
    }

    private static (Guid? From, Guid To) Key(DefaultTransition transition) => (transition.FromStageId, transition.ToStageId);
}
