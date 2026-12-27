using Nullref.HireHub.Services.Core.Features.Offer.Models;

namespace Nullref.HireHub.Services.Core.Features.Offer.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the Offer feature's
/// services.</summary>
public static class Extensions
{
    public static OfferLetterTemplateModel ToModel(this TenantDataContext.Entity.OfferLetterTemplate entity) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        Subject = entity.Subject,
        Body = entity.Body,
        Version = entity.Version,
    };

    public static OfferDeclineReasonModel ToModel(this TenantDataContext.Entity.OfferDeclineReason entity) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
    };

    /// <summary>Always returns compensation populated — ViewCompensation-stripping happens in
    /// OfferService, not here, so this stays a plain, unconditional entity-to-model
    /// mapping.</summary>
    public static OfferModel ToModel(this TenantDataContext.Entity.Offer entity) => new()
    {
        Id = entity.Id,
        TicketId = entity.TicketId,
        Status = entity.Status,
        CompensationAmount = entity.CompensationAmount,
        CompensationCurrency = entity.CompensationCurrency,
        StartDate = entity.StartDate,
        OfferLetterTemplateId = entity.OfferLetterTemplateId,
        RenderedSubject = entity.RenderedSubject,
        RenderedBody = entity.RenderedBody,
        Token = entity.Token,
        SubmittedForApprovalAt = entity.SubmittedForApprovalAt,
        ApprovedByUserId = entity.ApprovedByUserId,
        ApprovedAt = entity.ApprovedAt,
        RejectedByUserId = entity.RejectedByUserId,
        RejectedAt = entity.RejectedAt,
        RejectionReason = entity.RejectionReason,
        ExtendedAt = entity.ExtendedAt,
        SignedByName = entity.SignedByName,
        SignedAt = entity.SignedAt,
        OfferDeclineReasonId = entity.OfferDeclineReasonId,
        DeclinedAt = entity.DeclinedAt,
        RescindedAt = entity.RescindedAt,
        RescindedReason = entity.RescindedReason,
    };

    public static PublicOfferModel ToPublicModel(this TenantDataContext.Entity.Offer entity) => new()
    {
        Status = entity.Status,
        RenderedSubject = entity.RenderedSubject ?? string.Empty,
        RenderedBody = entity.RenderedBody ?? string.Empty,
    };
}
