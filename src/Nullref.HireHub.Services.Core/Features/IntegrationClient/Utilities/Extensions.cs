using Nullref.HireHub.Services.Core.Features.IntegrationClient.Models;

namespace Nullref.HireHub.Services.Core.Features.IntegrationClient.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the IntegrationClient feature's services.</summary>
public static class Extensions
{
    /// <summary>Maps a client with its already-resolved display names and its tokens. LastSeenAt is the latest
    /// LastUsedAt across those tokens.</summary>
    public static IntegrationClientModel ToModel(
        this TenantDataContext.Entity.IntegrationClient entity,
        string? defaultPipelineName,
        string? defaultRecruiterName,
        IReadOnlyCollection<DataStorage.AdminDataContext.Entity.ApiToken> tokens,
        IReadOnlyDictionary<Guid, string> roleNames,
        DateTime utcNow) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        Slug = entity.Slug,
        SourceLabel = entity.SourceLabel,
        IsActive = entity.IsActive,
        DefaultPipelineId = entity.DefaultPipelineId,
        DefaultPipelineName = defaultPipelineName,
        DefaultRecruiterUserId = entity.DefaultRecruiterUserId,
        DefaultRecruiterName = defaultRecruiterName,
        Description = entity.Description,
        CanReadPostings = entity.CanReadPostings,
        CanManageUsers = entity.CanManageUsers,
        SendUserInvites = entity.SendUserInvites,
        LinkExistingUsers = entity.LinkExistingUsers,
        DefaultUserRoleId = entity.DefaultUserRoleId,
        DefaultUserRoleName = entity.DefaultUserRoleId.HasValue ? roleNames.GetValueOrDefault(entity.DefaultUserRoleId.Value) : null,
        UserRoleMapping = entity.UserRoleMapping
            .Select(x => new IntegrationClientUserRoleModel { ExternalRole = x.ExternalRole, RoleId = x.RoleId, RoleName = roleNames.GetValueOrDefault(x.RoleId) })
            .ToList(),
        CreatedAt = DateTime.SpecifyKind(entity.CreatedTimestamp, DateTimeKind.Utc),
        LastSeenAt = tokens.Where(x => x.LastUsedAt.HasValue).Select(x => (DateTime?)DateTime.SpecifyKind(x.LastUsedAt!.Value, DateTimeKind.Utc)).Max(),
        Tokens = tokens.OrderByDescending(x => x.CreatedTimestamp).Select(x => x.ToClientTokenModel(utcNow)).ToList(),
    };

    /// <summary>Never maps TokenHash.</summary>
    public static IntegrationClientTokenModel ToClientTokenModel(this DataStorage.AdminDataContext.Entity.ApiToken entity, DateTime utcNow) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        ExpiresAt = entity.ExpiresAt.HasValue ? DateTime.SpecifyKind(entity.ExpiresAt.Value, DateTimeKind.Utc) : null,
        LastUsedAt = entity.LastUsedAt.HasValue ? DateTime.SpecifyKind(entity.LastUsedAt.Value, DateTimeKind.Utc) : null,
        IsExpired = entity.ExpiresAt.HasValue && entity.ExpiresAt.Value <= utcNow,
    };

    /// <summary>Empty or whitespace-only text becomes null; anything else is trimmed.</summary>
    public static string? TrimToNull(this string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
