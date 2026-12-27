using System.Security.Cryptography;
using System.Text;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;

/// <summary>One allowed move of a resolved workflow. FromStageId null = from any Active-kind stage.</summary>
public sealed record ResolvedTransition(Guid Id, string Name, Guid? FromStageId, Guid ToStageId);

/// <summary>
/// A pipeline's workflow as MoveStage enforces it: its stages plus the transitions that apply. Built by
/// <see cref="PipelineWorkflowResolver.Load"/>, the single resolver behind both the enforcement check
/// (ITransitionRuleEvaluationService.IsMoveAllowed) and GET /pipelines/{id}/workflow.
/// </summary>
public sealed class ResolvedWorkflow(
    Guid pipelineId,
    IReadOnlyList<TenantDataContext.Entity.PipelineStage> stages,
    IReadOnlyList<ResolvedTransition> transitions,
    bool usesDefaults)
{
    public Guid PipelineId { get; } = pipelineId;

    /// <summary>The pipeline's stages ordered by Ordinal.</summary>
    public IReadOnlyList<TenantDataContext.Entity.PipelineStage> Stages { get; } = stages;

    public IReadOnlyList<ResolvedTransition> Transitions { get; } = transitions;

    /// <summary>True when the pipeline has no persisted StageTransition rows and the set was derived on the fly.</summary>
    public bool UsesDefaults { get; } = usesDefaults;

    /// <summary>Whether a ticket on <paramref name="fromStageId"/> may move to <paramref name="toStageId"/>: an exact from-to
    /// transition, or a from-any transition (FromStageId null) when the from-stage is Active-kind. A from-stage that is not one of
    /// the pipeline's stages (a ticket left on a stage of another pipeline) is allowed to move, so staff can rescue it.</summary>
    public bool IsAllowed(Guid fromStageId, Guid toStageId)
    {
        var fromStage = Stages.FirstOrDefault(x => x.Id == fromStageId);
        if (fromStage == null)
            return true;

        return Transitions.Any(x => x.ToStageId == toStageId
            && (x.FromStageId == fromStageId || (x.FromStageId == null && fromStage.Kind == StageKindConstants.Active)));
    }

    /// <summary>The stages a ticket on <paramref name="fromStageId"/> may move to, in pipeline order.</summary>
    public IReadOnlyList<TenantDataContext.Entity.PipelineStage> AllowedTargets(Guid fromStageId)
        => Stages.Where(x => x.Id != fromStageId && IsAllowed(fromStageId, x.Id)).ToList();

    /// <summary>The refusal text: names both stages and lists where the ticket can go instead.</summary>
    public string DescribeRefusal(Guid fromStageId, Guid toStageId)
    {
        var fromName = Stages.FirstOrDefault(x => x.Id == fromStageId)?.Name ?? fromStageId.ToString();
        var toName = Stages.FirstOrDefault(x => x.Id == toStageId)?.Name ?? toStageId.ToString();
        var targets = AllowedTargets(fromStageId).Select(x => x.Name).ToList();
        var allowed = targets.Count == 0 ? "nowhere (it is a final stage)" : string.Join(", ", targets);

        return $"This pipeline's workflow does not allow moving a candidate from '{fromName}' to '{toName}'. From '{fromName}' they can move to: {allowed}.";
    }
}

/// <summary>Loads a pipeline's workflow: its persisted, active StageTransition rows, or, when the pipeline has no rows at all (a
/// pipeline created before workflows existed, or one whose stages have not been edited since), the defaults derived on the fly from
/// its stages. The pipeline counts as configured as soon as ANY row exists (active or not): from then on only the persisted, active
/// rows apply.</summary>
public static class PipelineWorkflowResolver
{
    public static async Task<ResolvedWorkflow> Load(TenantDataContextType tenantContext, Guid pipelineId)
    {
        var stages = await tenantContext.PipelineStage.AsNoTracking()
            .Where(x => x.PipelineId == pipelineId)
            .OrderBy(x => x.Ordinal)
            .ToListAsync();

        var rows = await tenantContext.StageTransition.AsNoTracking()
            .Where(x => x.PipelineId == pipelineId)
            .ToListAsync();

        if (rows.Count == 0)
        {
            var defaults = PipelineTransitionDefaults.Build(stages)
                .Select(x => new ResolvedTransition(SyntheticId(pipelineId, x.FromStageId, x.ToStageId), x.Name, x.FromStageId, x.ToStageId))
                .ToList();

            return new ResolvedWorkflow(pipelineId, stages, defaults, usesDefaults: true);
        }

        var persisted = rows
            .Where(x => x.IsActive)
            .OrderBy(x => x.Name)
            .Select(x => new ResolvedTransition(x.Id, x.Name, x.FromStageId, x.ToStageId))
            .ToList();

        return new ResolvedWorkflow(pipelineId, stages, persisted, usesDefaults: false);
    }

    /// <summary>A stable id for an on-the-fly default, so the same move has the same id on every call.</summary>
    private static Guid SyntheticId(Guid pipelineId, Guid? fromStageId, Guid toStageId)
    {
        var text = $"{pipelineId:N}|{(fromStageId.HasValue ? fromStageId.Value.ToString("N") : "any")}|{toStageId:N}";
        return new Guid(MD5.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
