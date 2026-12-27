using Nullref.HireHub.Services.Core.Features.JobKickoff.Models;

namespace Nullref.HireHub.Services.Core.Features.JobKickoff.Utilities;

/// <summary>Database-entity-to-UI-model conversion for the JobKickoff feature, same shape
/// Scorecard's own Utilities/Extensions.cs uses.</summary>
public static class Extensions
{
    public static JobKickoffModel ToModel(this TenantDataContext.Entity.JobKickoff entity) => new()
    {
        Id = entity.Id,
        JobId = entity.JobId,
        Objectives = entity.Objectives,
        Qualifications = entity.Qualifications,
        HiringManagerApprovedAt = entity.HiringManagerApprovedAt,
        HiringManagerApprovedByUserId = entity.HiringManagerApprovedByUserId,
        RecruiterApprovedAt = entity.RecruiterApprovedAt,
        RecruiterApprovedByUserId = entity.RecruiterApprovedByUserId,
        CoordinatorApprovedAt = entity.CoordinatorApprovedAt,
        CoordinatorApprovedByUserId = entity.CoordinatorApprovedByUserId,
    };
}
