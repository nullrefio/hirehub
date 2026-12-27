using Nullref.HireHub.Services.Core.Features.Interview.Models;

namespace Nullref.HireHub.Services.Core.Features.Interview.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the Interview feature's
/// services.</summary>
public static class Extensions
{
    public static InterviewPanelModel ToModel(this TenantDataContext.Entity.InterviewPanel entity) => new()
    {
        Id = entity.Id,
        TicketId = entity.TicketId,
        Status = entity.Status,
        ScheduledStart = entity.ScheduledStart,
        ScheduledEnd = entity.ScheduledEnd,
        Location = entity.Location,
        Notes = entity.Notes,
        InterviewSlotOfferId = entity.InterviewSlotOfferId,
        ParticipantUserIds = entity.Participants.Select(x => x.UserId).ToList(),
    };

    public static InterviewSlotOptionModel ToModel(this TenantDataContext.Entity.InterviewSlotOption entity) => new()
    {
        Id = entity.Id,
        Start = entity.Start,
        End = entity.End,
        WasSelected = entity.WasSelected,
    };

    public static InterviewSlotOfferModel ToModel(this TenantDataContext.Entity.InterviewSlotOffer entity) => new()
    {
        Id = entity.Id,
        TicketId = entity.TicketId,
        Token = entity.Token,
        Status = entity.Status,
        ExpiresAt = entity.ExpiresAt,
        CreatedByUserId = entity.CreatedByUserId,
        ParticipantUserIds = entity.ParticipantUserIds.ToList(),
        Options = entity.Options.Select(x => x.ToModel()).ToList(),
    };
}
