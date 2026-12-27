using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Pipeline.Models;
using Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Pipeline.Services;

public interface IPipelineService
{
    /// <summary>Every pipeline with its stages, stages ordered by Ordinal. The board calls this
    /// to build its columns.</summary>
    [QueryMethod]
    Task<ListItemsModel<PipelineModel>> List();

    [QueryMethod]
    Task<PipelineModel> Get(Guid id);

    /// <summary>The tenant's IsDefault pipeline. Seeded by TenantSeedDataService, so this should
    /// always resolve; a tenant without one is a provisioning bug, not a normal state.</summary>
    [QueryMethod]
    Task<PipelineModel> GetDefault();

    /// <summary>The pipeline's workflow as MoveStage enforces it: its stages and every allowed move between them (persisted
    /// transitions, or the defaults derived on the fly for a pipeline that has none yet). Read-only; feeds the "Explain workflow"
    /// graph. 404 for an unknown pipeline.</summary>
    [QueryMethod]
    Task<WorkflowModel> GetWorkflow(Guid id);

    [CommandMethod]
    Task<PipelineModel> Create(CreatePipelineModel model);

    /// <summary>The starter pipelines of the first-run setup wizard (static data; see <see cref="PipelineTemplateCatalog"/>).</summary>
    [QueryMethod]
    Task<ListItemsModel<PipelineTemplateModel>> ListTemplates();

    /// <summary>Creates a pipeline with the stages of a starter template, in one save (Chunk 48). With
    /// <c>MakeDefault</c> the new pipeline takes over as the tenant's default. Unknown template key: 422.</summary>
    [CommandMethod]
    Task<PipelineModel> CreateFromTemplate(CreatePipelineFromTemplateModel model);

    [CommandMethod]
    Task<PipelineModel> Update(Guid id, UpdatePipelineModel model);

    /// <summary>Appends a stage at the end of the pipeline and adds the default transitions that touch it (see
    /// <see cref="PipelineTransitionDefaults"/>).</summary>
    [CommandMethod]
    Task<PipelineStageModel> AddStage(Guid pipelineId, CreatePipelineStageModel model);

    [CommandMethod]
    Task<PipelineStageModel> UpdateStage(Guid stageId, UpdatePipelineStageModel model);

    /// <summary>Rewrites every stage's Ordinal to match the order given. Must list every stage
    /// in the pipeline — a partial list would leave duplicate ordinals. The default transitions that depend on the order (Advance,
    /// Send back, ...) are re-derived: new ones added, obsolete untouched-by-rules ones removed.</summary>
    [CommandMethod]
    Task ReorderStages(Guid pipelineId, ReorderPipelineStagesModel model);
}

/// <summary>
/// Pipelines and their stages. Deliberately has no stage-delete operation: a stage with tickets
/// on it, or with TicketStageTransition rows pointing at it, cannot be removed without the
/// draft-and-remap migration flow (FEATURES.md §5.3), which is a later chunk. If a caller needs
/// deletion, that is the signal to build that flow — not to improvise one here.
/// </summary>
[ScopedLifetime]
public class PipelineService(IServiceConfiguration serviceConfiguration) : ServiceBase(serviceConfiguration), IPipelineService
{
    public async Task<ListItemsModel<PipelineModel>> List()
        => new ListItemsModel<PipelineModel> { Items = await Project(TenantContext.Pipeline.AsNoTracking()).ToListAsync() };

    public async Task<PipelineModel> Get(Guid id)
    {
        return await Project(TenantContext.Pipeline.AsNoTracking().Where(x => x.Id == id))
            .FirstOrDefaultAsync()
            .ThrowIfNotFoundAsync(nameof(Get));
    }

    public async Task<PipelineModel> GetDefault()
    {
        return await Project(TenantContext.Pipeline.AsNoTracking().Where(x => x.IsDefault))
            .FirstOrDefaultAsync()
            .ThrowIfNotFoundAsync(nameof(GetDefault));
    }

    public async Task<WorkflowModel> GetWorkflow(Guid id)
    {
        var pipeline = await TenantContext.Pipeline.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(GetWorkflow));

        var workflow = await PipelineWorkflowResolver.Load(TenantContext, id);
        var ordinals = workflow.Stages.ToDictionary(x => x.Id, x => x.Ordinal);

        return new WorkflowModel
        {
            PipelineId = pipeline.Id,
            PipelineName = pipeline.Name,
            Stages = workflow.Stages.Select(x => x.ToModel()).ToList(),
            Transitions = workflow.Transitions
                .Where(x => ordinals.ContainsKey(x.ToStageId) && (x.FromStageId == null || ordinals.ContainsKey(x.FromStageId.Value)))
                .OrderBy(x => x.FromStageId == null ? -1 : ordinals[x.FromStageId.Value])
                .ThenBy(x => ordinals[x.ToStageId])
                .ThenBy(x => x.Name)
                .Select(x => new PipelineTransitionModel { Id = x.Id, Name = x.Name, FromStageId = x.FromStageId, ToStageId = x.ToStageId })
                .ToList(),
        };
    }

    public async Task<PipelineModel> Create(CreatePipelineModel model)
    {
        var entity = new TenantDataContext.Entity.Pipeline
        {
            Name = model.Name,
            Description = model.Description,
            IsDefault = false,
            IsActive = true,
        };

        TenantContext.Pipeline.Add(entity);
        await TenantContext.SaveChangesAsync();

        return await Get(entity.Id);
    }

    public Task<ListItemsModel<PipelineTemplateModel>> ListTemplates()
        => Task.FromResult(new ListItemsModel<PipelineTemplateModel> { Items = PipelineTemplateCatalog.All.ToList() });

    public async Task<PipelineModel> CreateFromTemplate(CreatePipelineFromTemplateModel model)
    {
        var template = PipelineTemplateCatalog.Find(model.TemplateKey)
            ?? throw new RequestValidationException(nameof(CreatePipelineFromTemplateModel.TemplateKey), $"Unknown pipeline template '{model.TemplateKey}'.");

        var name = string.IsNullOrWhiteSpace(model.Name) ? template.Name : model.Name.Trim();
        if (name.Length > TenantDataContext.Entity.Pipeline.MaxLengthValues.Name)
            throw new RequestValidationException(nameof(CreatePipelineFromTemplateModel.Name), $"The name must be at most {TenantDataContext.Entity.Pipeline.MaxLengthValues.Name} characters.");

        var entity = new TenantDataContext.Entity.Pipeline
        {
            Name = name,
            Description = template.Description,
            IsDefault = false,
            IsActive = true,
        };

        for (var ordinal = 0; ordinal < template.Stages.Count; ordinal++)
        {
            var stage = template.Stages[ordinal];
            entity.Stages.Add(new TenantDataContext.Entity.PipelineStage
            {
                Name = stage.Name,
                CandidateFacingName = stage.Name,
                Ordinal = ordinal,
                Kind = stage.Kind,
                Milestone = stage.Milestone,
                IsSelectionProcedure = stage.IsSelectionProcedure,
                TargetDays = stage.TargetDays,
            });
        }

        // The starter workflow goes in the same save as the pipeline and its stages, so a failure leaves no half-built pipeline.
        foreach (var transition in PipelineTransitionDefaults.Build(entity.Stages))
            TenantContext.StageTransition.Add(PipelineTransitionMaintenance.ToEntity(entity.Id, transition));

        TenantContext.Pipeline.Add(entity);
        await TenantContext.SaveChangesAsync();

        if (model.MakeDefault)
            await MakeDefault(entity.Id);

        return await Get(entity.Id);
    }

    /// <summary>Moves IsDefault to <paramref name="pipelineId"/>. The filtered unique index allows one default per tenant
    /// and a single save could update the new row before the old one, so the old default is cleared first, in its own
    /// save, inside one transaction on a real database (the InMemory provider used by the tests has none).</summary>
    private async Task MakeDefault(Guid pipelineId)
    {
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction = null;
        if (TenantContext.Database.IsRelational())
            transaction = await TenantContext.Database.BeginTransactionAsync();

        try
        {
            var current = await TenantContext.Pipeline.Where(x => x.IsDefault && x.Id != pipelineId).ToListAsync();
            foreach (var pipeline in current)
                pipeline.IsDefault = false;
            await TenantContext.SaveChangesAsync();

            var target = await TenantContext.Pipeline.FirstAsync(x => x.Id == pipelineId);
            target.IsDefault = true;
            await TenantContext.SaveChangesAsync();

            if (transaction != null)
                await transaction.CommitAsync();
        }
        finally
        {
            if (transaction != null)
                await transaction.DisposeAsync();
        }
    }

    public async Task<PipelineModel> Update(Guid id, UpdatePipelineModel model)
    {
        var entity = await TenantContext.Pipeline
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        entity.Name = model.Name;
        entity.Description = model.Description;
        entity.IsActive = model.IsActive;
        await TenantContext.SaveChangesAsync();

        return await Get(id);
    }

    public async Task<PipelineStageModel> AddStage(Guid pipelineId, CreatePipelineStageModel model)
    {
        model.Validate();

        await TenantContext.Pipeline
            .FirstOrDefaultAsync(x => x.Id == pipelineId)
            .ThrowIfNotFoundAsync(nameof(AddStage));

        var existingStages = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => x.PipelineId == pipelineId)
            .ToListAsync();
        var nextOrdinal = existingStages.Count == 0 ? -1 : existingStages.Max(x => x.Ordinal);

        var entity = new TenantDataContext.Entity.PipelineStage
        {
            PipelineId = pipelineId,
            Name = model.Name,
            CandidateFacingName = model.CandidateFacingName,
            Ordinal = nextOrdinal + 1,
            Kind = model.Kind,
            Milestone = model.Milestone,
            IsSelectionProcedure = model.IsSelectionProcedure,
            TargetDays = model.TargetDays,
            MinTickets = model.MinTickets,
            MaxTickets = model.MaxTickets,
        };

        TenantContext.PipelineStage.Add(entity);

        // The defaults that touch the new stage (and any that only exist because it is there) go in the same save.
        var before = PipelineTransitionDefaults.Build(existingStages);
        var after = PipelineTransitionDefaults.Build(existingStages.Append(entity));
        if (!PipelineTransitionMaintenance.SamePairs(before, after))
            await PipelineTransitionMaintenance.Sync(TenantContext, pipelineId, before, after);

        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<PipelineStageModel> UpdateStage(Guid stageId, UpdatePipelineStageModel model)
    {
        model.Validate();

        var entity = await TenantContext.PipelineStage
            .FirstOrDefaultAsync(x => x.Id == stageId)
            .ThrowIfNotFoundAsync(nameof(UpdateStage));

        // A different Kind or Milestone can change which default transitions apply: re-derive them in the same save.
        var siblings = await TenantContext.PipelineStage.Where(x => x.PipelineId == entity.PipelineId).ToListAsync();
        var before = PipelineTransitionDefaults.Build(siblings);

        entity.Name = model.Name;
        entity.CandidateFacingName = model.CandidateFacingName;
        entity.Kind = model.Kind;
        entity.Milestone = model.Milestone;
        entity.IsSelectionProcedure = model.IsSelectionProcedure;
        entity.TargetDays = model.TargetDays;
        entity.MinTickets = model.MinTickets;
        entity.MaxTickets = model.MaxTickets;

        var after = PipelineTransitionDefaults.Build(siblings);
        if (!PipelineTransitionMaintenance.SamePairs(before, after))
            await PipelineTransitionMaintenance.Sync(TenantContext, entity.PipelineId, before, after);

        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task ReorderStages(Guid pipelineId, ReorderPipelineStagesModel model)
    {
        var stages = await TenantContext.PipelineStage
            .Where(x => x.PipelineId == pipelineId)
            .ToListAsync();

        if (stages.Count == 0)
            throw new KeyNotFoundException($"{nameof(ReorderStages)}: pipeline {pipelineId} has no stages.");

        // Reject a partial list up front. (PipelineId, Ordinal) is uniquely indexed, so a partial
        // reorder would fail at SaveChanges with an opaque constraint violation instead.
        var given = model.OrderedStageIds.Distinct().ToList();
        if (given.Count != stages.Count || stages.Any(x => !given.Contains(x.Id)))
        {
            throw new ArgumentException(
                $"{nameof(ReorderStages)}: expected every stage of pipeline {pipelineId} " +
                $"({stages.Count} stages), got {given.Count}.");
        }

        var defaultsBefore = PipelineTransitionDefaults.Build(stages);

        // Two passes with a negative offset in between: ordinals are uniquely indexed, so
        // assigning final values directly would transiently collide with a stage that still
        // holds the target ordinal.
        for (var i = 0; i < stages.Count; i++)
            stages[i].Ordinal = -(i + 1);

        await TenantContext.SaveChangesAsync();

        for (var i = 0; i < given.Count; i++)
            stages.Single(x => x.Id == given[i]).Ordinal = i;

        // The order decides Advance/Send back/Fast-track: re-derive the defaults with the final save.
        var defaultsAfter = PipelineTransitionDefaults.Build(stages);
        if (!PipelineTransitionMaintenance.SamePairs(defaultsBefore, defaultsAfter))
            await PipelineTransitionMaintenance.Sync(TenantContext, pipelineId, defaultsBefore, defaultsAfter);

        await TenantContext.SaveChangesAsync();
    }

    private static IQueryable<PipelineModel> Project(IQueryable<TenantDataContext.Entity.Pipeline> pipelines) =>
        pipelines.Select(x => new PipelineModel
        {
            Id = x.Id,
            Name = x.Name,
            Description = x.Description,
            IsDefault = x.IsDefault,
            IsActive = x.IsActive,
            Stages = x.Stages
                .OrderBy(s => s.Ordinal)
                .Select(s => new PipelineStageModel
                {
                    Id = s.Id,
                    PipelineId = s.PipelineId,
                    Name = s.Name,
                    CandidateFacingName = s.CandidateFacingName,
                    Ordinal = s.Ordinal,
                    Kind = s.Kind,
                    Milestone = s.Milestone,
                    IsSelectionProcedure = s.IsSelectionProcedure,
                    TargetDays = s.TargetDays,
                    MinTickets = s.MinTickets,
                    MaxTickets = s.MaxTickets,
                }).ToList(),
        });
}
