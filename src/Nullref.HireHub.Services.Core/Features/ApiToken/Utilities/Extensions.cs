using Nullref.HireHub.Services.Core.Features.ApiToken.Models;

namespace Nullref.HireHub.Services.Core.Features.ApiToken.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the ApiToken feature's services.</summary>
public static class Extensions
{
    /// <summary>Never maps TokenHash: the hash stays inside the service layer.</summary>
    public static ApiTokenModel ToModel(this DataStorage.AdminDataContext.Entity.ApiToken entity, DateTime utcNow, string? integrationClientName = null) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        Description = entity.Description,
        CreatedAt = DateTime.SpecifyKind(entity.CreatedTimestamp, DateTimeKind.Utc),
        CreatedBy = string.IsNullOrWhiteSpace(entity.CreatedByName) ? null : entity.CreatedByName,
        ExpiresAt = entity.ExpiresAt.HasValue ? DateTime.SpecifyKind(entity.ExpiresAt.Value, DateTimeKind.Utc) : null,
        LastUsedAt = entity.LastUsedAt.HasValue ? DateTime.SpecifyKind(entity.LastUsedAt.Value, DateTimeKind.Utc) : null,
        IsExpired = entity.ExpiresAt.HasValue && entity.ExpiresAt.Value <= utcNow,
        IntegrationClientId = entity.IntegrationClientId,
        IntegrationClientName = integrationClientName,
    };

    /// <summary>Normalizes a client-supplied instant to UTC: an unspecified kind is taken to be
    /// UTC already (the contract says ISO-8601 UTC), a local one is converted. Npgsql refuses to
    /// write a non-UTC DateTime to a timestamptz column, so every stored value goes through this.</summary>
    public static DateTime ToUtcInstant(this DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
