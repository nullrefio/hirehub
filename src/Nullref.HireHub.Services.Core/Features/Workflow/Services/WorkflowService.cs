using Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;
using Nullref.HireHub.Services.Core.Features.Workflow.Models;
using Nullref.HireHub.Services.Core.Features.Workflow.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Workflow.Services;

public interface IWorkflowService
{
    /// <summary>Every StageTransition on a pipeline, rules and effects included.</summary>
    [QueryMethod]
    Task<ListItemsModel<StageTransitionModel>> ListForPipeline(Guid pipelineId);

    Task<StageTransitionModel> Get(Guid id);

    [CommandMethod]
    Task<StageTransitionModel> Create(CreateStageTransitionModel model);

    [CommandMethod]
    Task<StageTransitionModel> Update(Guid id, UpdateStageTransitionModel model);

    /// <summary>Cascades the StageTransition's own rules and effects. Never touches, and is never
    /// referenced by, any TicketStageTransition history row (TIER0-CHUNK16-SPEC.md §4). Deleting the last transition of a pipeline
    /// puts it back on the defaults derived from its stages, not on "anything goes".</summary>
    [CommandMethod]
    Task Delete(Guid id);

    [CommandMethod]
    Task<TransitionRuleModel> AddRule(Guid stageTransitionId, CreateTransitionRuleModel model);

    [CommandMethod]
    Task<TransitionRuleModel> UpdateRule(Guid ruleId, UpdateTransitionRuleModel model);

    [CommandMethod]
    Task DeleteRule(Guid ruleId);

    [CommandMethod]
    Task<TransitionEffectModel> AddEffect(Guid stageTransitionId, CreateTransitionEffectModel model);

    [CommandMethod]
    Task<TransitionEffectModel> UpdateEffect(Guid effectId, UpdateTransitionEffectModel model);

    [CommandMethod]
    Task DeleteEffect(Guid effectId);
}

/// <summary>
/// CRUD for StageTransition/TransitionRule/TransitionEffect (TIER0-CHUNK16-SPEC.md §4/§7) — pure
/// pipeline configuration. A StageTransition/rule/effect can be added, edited or removed at any
/// time, including on a pipeline with tickets actively on it (§1's "live pipeline editing" scope
/// note); the change applies to the very next MoveStage call, no draft/publish flow.
///
/// Create/Update on StageTransition enforce the two filtered-uniqueness rules
/// (StageTransitionConfiguration's own two filtered unique indexes) in the service layer too —
/// the same "index plus service check" pattern Pipeline.IsDefault/PipelineStage.Ordinal already
/// use — so a violation surfaces as a clean ArgumentException rather than a raw Postgres
/// constraint error.
/// </summary>
[ScopedLifetime]
public class WorkflowService(IServiceConfiguration serviceConfiguration) : ServiceBase(serviceConfiguration), IWorkflowService
{
    public async Task<ListItemsModel<StageTransitionModel>> ListForPipeline(Guid pipelineId)
        => new ListItemsModel<StageTransitionModel> { Items = await Project(TenantContext.StageTransition.AsNoTracking().Where(x => x.PipelineId == pipelineId)) };

    public async Task<StageTransitionModel> Get(Guid id)
    {
        var results = await Project(TenantContext.StageTransition.AsNoTracking().Where(x => x.Id == id));
        return results.FirstOrDefault().ThrowIfNotFound(nameof(Get));
    }

    public async Task<StageTransitionModel> Create(CreateStageTransitionModel model)
    {
        model.Validate();

        await TenantContext.Pipeline.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == model.PipelineId)
            .ThrowIfNotFoundAsync(nameof(Create));

        await EnsureStageBelongsToPipeline(model.PipelineId, model.ToStageId, nameof(Create));
        if (model.FromStageId != null)
            await EnsureStageBelongsToPipeline(model.PipelineId, model.FromStageId.Value, nameof(Create));

        // A pipeline with no persisted transitions is running on the defaults derived on the fly. Persist them first, or this first
        // row would turn "every default move is allowed" into "only this move is allowed".
        await PipelineTransitionMaintenance.MaterialiseIfEmpty(TenantContext, model.PipelineId);
        await TenantContext.SaveChangesAsync();

        // A row at this exact key may already exist: either a still-unclaimed default (the usual case: attaching rules to, or
        // renaming, a materialized default such as Interview -> Offer) or an actual duplicate of a tenant-authored transition.
        // Materializing the FULL default set (not just the pair being created) means a later Create call for a DIFFERENT
        // default pair can hit this too, so the check is not limited to the call that just materialized the rows.
        var existing = await TenantContext.StageTransition
            .FirstOrDefaultAsync(x => x.PipelineId == model.PipelineId && x.FromStageId == model.FromStageId && x.ToStageId == model.ToStageId);

        if (existing != null)
        {
            var stages = await TenantContext.PipelineStage.AsNoTracking().Where(x => x.PipelineId == model.PipelineId).ToListAsync();
            var defaultName = PipelineTransitionDefaults.Build(stages)
                .FirstOrDefault(d => d.FromStageId == model.FromStageId && d.ToStageId == model.ToStageId)?.Name;

            if (defaultName != null && existing.Name == defaultName && existing.IsActive)
            {
                existing.Name = model.Name;
                existing.IsActive = model.IsActive;
                await TenantContext.SaveChangesAsync();

                return await Get(existing.Id);
            }
        }

        await EnsureUnique(model.PipelineId, model.FromStageId, model.ToStageId, excludingId: null);

        var entity = new TenantDataContext.Entity.StageTransition
        {
            PipelineId = model.PipelineId,
            FromStageId = model.FromStageId,
            ToStageId = model.ToStageId,
            Name = model.Name,
            IsActive = model.IsActive,
        };

        TenantContext.StageTransition.Add(entity);
        await TenantContext.SaveChangesAsync();

        return await Get(entity.Id);
    }

    public async Task<StageTransitionModel> Update(Guid id, UpdateStageTransitionModel model)
    {
        model.Validate();

        var entity = await TenantContext.StageTransition
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        await EnsureStageBelongsToPipeline(entity.PipelineId, model.ToStageId, nameof(Update));
        if (model.FromStageId != null)
            await EnsureStageBelongsToPipeline(entity.PipelineId, model.FromStageId.Value, nameof(Update));

        await EnsureUnique(entity.PipelineId, model.FromStageId, model.ToStageId, excludingId: id);

        entity.FromStageId = model.FromStageId;
        entity.ToStageId = model.ToStageId;
        entity.Name = model.Name;
        entity.IsActive = model.IsActive;

        await TenantContext.SaveChangesAsync();

        return await Get(id);
    }

    public async Task Delete(Guid id)
    {
        // Rules/Effects removed explicitly rather than left to the FK cascade — EF will not
        // cascade to dependents it is already tracking (TicketService.Delete's own comment on
        // TicketStageTransition documents the same InMemory-vs-Postgres behavior gap).
        var entity = await TenantContext.StageTransition
            .Include(x => x.Rules)
            .Include(x => x.Effects)
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Delete));

        TenantContext.TransitionRule.RemoveRange(entity.Rules);
        TenantContext.TransitionEffect.RemoveRange(entity.Effects);
        TenantContext.StageTransition.Remove(entity);

        await TenantContext.SaveChangesAsync();
    }

    public async Task<TransitionRuleModel> AddRule(Guid stageTransitionId, CreateTransitionRuleModel model)
    {
        model.Validate();

        await TenantContext.StageTransition.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == stageTransitionId)
            .ThrowIfNotFoundAsync(nameof(AddRule));

        var entity = new TenantDataContext.Entity.TransitionRule
        {
            StageTransitionId = stageTransitionId,
            RuleKind = model.RuleKind,
            Phase = model.Phase,
            Config = model.Config.ToEntity(),
            Ordinal = model.Ordinal,
            ErrorMessage = model.ErrorMessage,
        };

        TenantContext.TransitionRule.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<TransitionRuleModel> UpdateRule(Guid ruleId, UpdateTransitionRuleModel model)
    {
        model.Validate();

        var entity = await TenantContext.TransitionRule
            .FirstOrDefaultAsync(x => x.Id == ruleId)
            .ThrowIfNotFoundAsync(nameof(UpdateRule));

        entity.RuleKind = model.RuleKind;
        entity.Phase = model.Phase;
        entity.Config = model.Config.ToEntity();
        entity.Ordinal = model.Ordinal;
        entity.ErrorMessage = model.ErrorMessage;

        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task DeleteRule(Guid ruleId)
    {
        var entity = await TenantContext.TransitionRule
            .FirstOrDefaultAsync(x => x.Id == ruleId)
            .ThrowIfNotFoundAsync(nameof(DeleteRule));

        TenantContext.TransitionRule.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }

    public async Task<TransitionEffectModel> AddEffect(Guid stageTransitionId, CreateTransitionEffectModel model)
    {
        model.Validate();

        await TenantContext.StageTransition.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == stageTransitionId)
            .ThrowIfNotFoundAsync(nameof(AddEffect));

        var entity = new TenantDataContext.Entity.TransitionEffect
        {
            StageTransitionId = stageTransitionId,
            EffectKind = model.EffectKind,
            Config = model.Config.ToEntity(),
            Ordinal = model.Ordinal,
        };

        TenantContext.TransitionEffect.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<TransitionEffectModel> UpdateEffect(Guid effectId, UpdateTransitionEffectModel model)
    {
        model.Validate();

        var entity = await TenantContext.TransitionEffect
            .FirstOrDefaultAsync(x => x.Id == effectId)
            .ThrowIfNotFoundAsync(nameof(UpdateEffect));

        entity.EffectKind = model.EffectKind;
        entity.Config = model.Config.ToEntity();
        entity.Ordinal = model.Ordinal;

        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task DeleteEffect(Guid effectId)
    {
        var entity = await TenantContext.TransitionEffect
            .FirstOrDefaultAsync(x => x.Id == effectId)
            .ThrowIfNotFoundAsync(nameof(DeleteEffect));

        TenantContext.TransitionEffect.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }

    /// <summary>TIER0-CHUNK16-SPEC.md §4's two filtered unique indexes, re-checked in the service
    /// layer: at most one specific StageTransition per (PipelineId, FromStageId, ToStageId), and
    /// at most one global StageTransition per (PipelineId, ToStageId).</summary>
    private async Task EnsureUnique(Guid pipelineId, Guid? fromStageId, Guid toStageId, Guid? excludingId)
    {
        var query = TenantContext.StageTransition.AsNoTracking()
            .Where(x => x.PipelineId == pipelineId && x.FromStageId == fromStageId && x.ToStageId == toStageId);

        if (excludingId != null)
            query = query.Where(x => x.Id != excludingId.Value);

        if (await query.AnyAsync())
        {
            throw new ArgumentException(fromStageId == null
                ? $"{nameof(EnsureUnique)}: a global StageTransition into stage {toStageId} of pipeline {pipelineId} already exists."
                : $"{nameof(EnsureUnique)}: a StageTransition from stage {fromStageId} to stage {toStageId} of pipeline {pipelineId} already exists.");
        }
    }

    private async Task EnsureStageBelongsToPipeline(Guid pipelineId, Guid stageId, string caller)
    {
        var belongs = await TenantContext.PipelineStage.AsNoTracking()
            .AnyAsync(x => x.Id == stageId && x.PipelineId == pipelineId);

        if (!belongs)
            throw new ArgumentException($"{caller}: stage {stageId} does not belong to pipeline {pipelineId}.");
    }

    /// <summary>Loads StageTransitions with their Rules/Effects and maps to models in memory.
    /// Can no longer be a single translated IQueryable&lt;StageTransitionModel&gt; projection: since
    /// CONVENTIONS.md A11 split Config into distinct entity/model types, mapping Config requires
    /// a real method call (ToModel()) that EF cannot translate to SQL — see Extensions.cs's own
    /// note. Filtering (the caller's Where) still happens in the query; only the final shaping
    /// happens client-side.</summary>
    private static async Task<List<StageTransitionModel>> Project(IQueryable<TenantDataContext.Entity.StageTransition> transitions)
    {
        var entities = await transitions
            .Include(x => x.Rules)
            .Include(x => x.Effects)
            .ToListAsync();

        return entities.Select(x => x.ToModel()).ToList();
    }
}
