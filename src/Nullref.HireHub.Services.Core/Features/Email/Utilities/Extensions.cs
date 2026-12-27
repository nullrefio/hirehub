using Nullref.HireHub.Services.Core.Features.Email.Models;

namespace Nullref.HireHub.Services.Core.Features.Email.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the Email feature's services.</summary>
public static class Extensions
{
    public static EmailTemplateModel ToModel(this TenantDataContext.Entity.EmailTemplate entity) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        Subject = entity.Subject,
        Body = entity.Body,
    };

    public static OutcomeReasonModel ToModel(this TenantDataContext.Entity.OutcomeReason entity) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        StageKind = entity.StageKind,
        DefaultEmailTemplateId = entity.DefaultEmailTemplateId,
    };

    public static TicketEmailModel ToModel(this TenantDataContext.Entity.TicketEmail entity) => new()
    {
        Id = entity.Id,
        TicketId = entity.TicketId,
        EmailTemplateId = entity.EmailTemplateId,
        ToEmail = entity.ToEmail,
        Subject = entity.Subject,
        Body = entity.Body,
        SentByUserId = entity.SentByUserId,
        SentAt = entity.SentAt,
    };
}
