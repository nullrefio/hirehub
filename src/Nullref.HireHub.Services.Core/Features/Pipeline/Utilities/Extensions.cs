using Nullref.HireHub.Services.Core.Features.Pipeline.Models;

namespace Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the Pipeline feature's services.</summary>
public static class Extensions
{
    public static PipelineStageModel ToModel(this TenantDataContext.Entity.PipelineStage entity) => new()
    {
        Id = entity.Id,
        PipelineId = entity.PipelineId,
        Name = entity.Name,
        CandidateFacingName = entity.CandidateFacingName,
        Ordinal = entity.Ordinal,
        Kind = entity.Kind,
        Milestone = entity.Milestone,
        IsSelectionProcedure = entity.IsSelectionProcedure,
        TargetDays = entity.TargetDays,
        MinTickets = entity.MinTickets,
        MaxTickets = entity.MaxTickets,
    };
}
