using Nullref.HireHub.Services.Core.Features.CustomField.Models;

namespace Nullref.HireHub.Services.Core.Features.CustomField.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the CustomField feature's services.</summary>
public static class Extensions
{
    public static CustomFieldModel ToModel(this TenantDataContext.Entity.CustomField entity) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        Type = entity.Type,
        IsRequired = entity.IsRequired,
        DisplayOrder = entity.DisplayOrder,
        IsConfidential = entity.IsConfidential,
        GhostText = entity.GhostText,
    };
}
