using Nullref.HireHub.Services.Core.Features.Chat.Models;

namespace Nullref.HireHub.Services.Core.Features.Chat.Utilities;

public static class Extensions
{
    public static ChatChannelModel ToModel(this TenantDataContext.Entity.ChatChannel entity) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        Provider = entity.Provider,
        WebhookUrlHint = entity.WebhookUrlHint,
        Events = entity.Events.Distinct().Order().ToList(),
        IncludeCandidateNames = entity.IncludeCandidateNames,
        IsActive = entity.IsActive,
        LastDeliveredAt = entity.LastDeliveredAt,
        LastError = entity.LastError,
    };
}
