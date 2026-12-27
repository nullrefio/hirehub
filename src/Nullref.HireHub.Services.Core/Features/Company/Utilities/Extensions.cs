using Nullref.HireHub.Services.Core.Features.Company.Models;

namespace Nullref.HireHub.Services.Core.Features.Company.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the Company feature's services.</summary>
public static class Extensions
{
    public static CompanyModel ToModel(this TenantDataContext.Entity.Company entity) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        Website = entity.Website,
        Address = entity.Address,
        RequireOpeningsForJobs = entity.RequireOpeningsForJobs,
        RequireOpeningsForHires = entity.RequireOpeningsForHires,
        RequireCompensationRangeForPosting = entity.RequireCompensationRangeForPosting,
        GuaranteedOutcomeNotificationEnabled = entity.GuaranteedOutcomeNotificationEnabled,
        ShowOutcomeReasonToCandidates = entity.ShowOutcomeReasonToCandidates,
        SlaAlertingEnabled = entity.SlaAlertingEnabled,
        AutomationsEnabled = entity.AutomationsEnabled,
        RetentionPurgeEnabled = entity.RetentionPurgeEnabled,
        IdentityVerificationEnabled = entity.IdentityVerificationEnabled,
        FeedbackRemindersEnabled = entity.FeedbackRemindersEnabled,
        FeedbackReminderAfterHours = entity.FeedbackReminderAfterHours,
        BoardHideClosedAfterDays = entity.BoardHideClosedAfterDays,
        BoardCardColorMode = entity.BoardCardColorMode,
        BoardCardPills = entity.BoardCardPills?.ToList(),
        BlockSubmitWhenCredentialsMissing = entity.BlockSubmitWhenCredentialsMissing,
        SubmittalFeedbackHours = entity.SubmittalFeedbackHours,
        SubmittalOwnershipDays = entity.SubmittalOwnershipDays,
        BlockDuplicateSubmittals = entity.BlockDuplicateSubmittals,
        WallboardShowsNames = entity.WallboardShowsNames,
        ShowHcssMeasureIds = entity.ShowHcssMeasureIds,
        LocalRadiusMiles = entity.LocalRadiusMiles,
        LogoUrl = entity.LogoUrl,
        PrimaryColorHex = entity.PrimaryColorHex,
        Headline = entity.Headline,
        CareerSiteDescription = entity.CareerSiteDescription,
    };
}
