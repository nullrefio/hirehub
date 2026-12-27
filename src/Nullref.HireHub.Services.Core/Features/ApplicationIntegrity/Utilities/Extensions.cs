using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Models;

namespace Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the ApplicationIntegrity feature's
/// services.</summary>
public static class Extensions
{
    public static SpamBlocklistEntryModel ToModel(this TenantDataContext.Entity.SpamBlocklistEntry entity) => new()
    {
        Id = entity.Id,
        Type = entity.Type,
        Value = entity.Value,
        Notes = entity.Notes,
        AddedByUserId = entity.AddedByUserId,
    };
}
