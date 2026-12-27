using Nullref.HireHub.Services.Core.Features.Assignment.Models;

namespace Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

/// <summary>Database-entity-to-UI-model conversions of the Assignment feature's catalog (Chunk 67a).</summary>
public static class Extensions
{
    public static AssignmentCancellationReasonModel ToModel(this TenantDataContext.Entity.AssignmentCancellationReason entity) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        DefaultCancelledBy = entity.DefaultCancelledBy,
        IsActive = entity.IsActive,
        SortOrder = entity.SortOrder,
    };
}
