using Nullref.HireHub.Services.Core.Features.RecordKeeping.Models;

namespace Nullref.HireHub.Services.Core.Features.RecordKeeping.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the RecordKeeping feature's
/// services.</summary>
public static class Extensions
{
    public static LegalHoldModel ToModel(this TenantDataContext.Entity.LegalHold entity) => new()
    {
        Id = entity.Id,
        Scope = entity.Scope,
        ScopeId = entity.ScopeId,
        OpenedAt = entity.OpenedAt,
        OpenedByUserId = entity.OpenedByUserId,
        MatterRef = entity.MatterRef,
        ClosedAt = entity.ClosedAt,
        ClosedByUserId = entity.ClosedByUserId,
    };

    public static RetentionPolicyModel ToModel(this TenantDataContext.Entity.RetentionPolicy entity) => new()
    {
        Id = entity.Id,
        RecordClass = entity.RecordClass,
        DurationDays = entity.DurationDays,
        Basis = entity.Basis,
        Jurisdiction = entity.Jurisdiction,
        SetByUserId = entity.SetByUserId,
        ValidFrom = entity.ValidFrom,
        ValidTo = entity.ValidTo,
    };
}
