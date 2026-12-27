using Nullref.Common.EFFunctional;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;
using Nullref.HireHub.Services.Core.Features.Company.Models;
using Nullref.HireHub.Services.Core.Features.Company.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Company.Services;

public interface ICompanyService
{
    [QueryMethod]
    Task<CompanyModel> Get();
    [CommandMethod]
    Task<CompanyModel> Create(UpdateCompanyModel model);
    [CommandMethod]
    Task<CompanyModel> Update(UpdateCompanyModel model);
}

/// <summary>The tenant's single Company row (ManageCompanySettings-gated at the controller).</summary>
[ScopedLifetime]
public class CompanyService(IServiceConfiguration serviceConfiguration) : ServiceBase(serviceConfiguration), ICompanyService
{
    public async Task<CompanyModel> Get()
    {
        var entity = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
        entity ??= new TenantDataContext.Entity.Company { Name = string.Empty };
        return entity.ToModel();
    }

    public async Task<CompanyModel> Create(UpdateCompanyModel model)
    {
        model.Validate();

        await TenantContext.Company
            .FirstOrDefaultAsync()
            .ThrowIfExistsAsync(nameof(Create));

        var entity = new TenantDataContext.Entity.Company
        {
            Name = model.Name,
            Website = model.Website,
            Address = model.Address,
            RequireOpeningsForJobs = model.RequireOpeningsForJobs,
            RequireOpeningsForHires = model.RequireOpeningsForHires,
            RequireCompensationRangeForPosting = model.RequireCompensationRangeForPosting,
            GuaranteedOutcomeNotificationEnabled = model.GuaranteedOutcomeNotificationEnabled,
            ShowOutcomeReasonToCandidates = model.ShowOutcomeReasonToCandidates,
            SlaAlertingEnabled = model.SlaAlertingEnabled,
            AutomationsEnabled = model.AutomationsEnabled,
            // RetentionPurgeEnabled/IdentityVerificationEnabled were missing from this initializer
            // (RetentionPurgeEnabled: a real, pre-existing bug found and fixed here, TIER0-CHUNK22-SPEC.md
            // Chunk 22 Session 0 — Update already set it correctly, Create never did, so a
            // newly-created tenant's Company row always got RetentionPurgeEnabled = false regardless
            // of what the create request specified). Both now set explicitly.
            RetentionPurgeEnabled = model.RetentionPurgeEnabled,
            IdentityVerificationEnabled = model.IdentityVerificationEnabled,
            FeedbackRemindersEnabled = model.FeedbackRemindersEnabled,
            FeedbackReminderAfterHours = model.FeedbackReminderAfterHours,
            BoardHideClosedAfterDays = model.BoardHideClosedAfterDays,
            BoardCardColorMode = model.BoardCardColorMode,
            BoardCardPills = BoardCardPillRules.ToStored(model.BoardCardPills),
            BlockSubmitWhenCredentialsMissing = model.BlockSubmitWhenCredentialsMissing,
            SubmittalFeedbackHours = model.SubmittalFeedbackHours,
            SubmittalOwnershipDays = model.SubmittalOwnershipDays,
            BlockDuplicateSubmittals = model.BlockDuplicateSubmittals,
            WallboardShowsNames = model.WallboardShowsNames,
            ShowHcssMeasureIds = model.ShowHcssMeasureIds,
            LocalRadiusMiles = model.LocalRadiusMiles,
            LogoUrl = model.LogoUrl,
            PrimaryColorHex = model.PrimaryColorHex,
            Headline = model.Headline,
            CareerSiteDescription = model.CareerSiteDescription,
        };
        TenantContext.Company.Add(entity);

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task<CompanyModel> Update(UpdateCompanyModel model)
    {
        model.Validate();

        var entity = await TenantContext.Company
            .FirstOrDefaultAsync()
            .ThrowIfNotFoundAsync(nameof(Update));

        entity.Name = model.Name;
        entity.Website = model.Website;
        entity.Address = model.Address;
        entity.RequireOpeningsForJobs = model.RequireOpeningsForJobs;
        entity.RequireOpeningsForHires = model.RequireOpeningsForHires;
        entity.RequireCompensationRangeForPosting = model.RequireCompensationRangeForPosting;
        entity.GuaranteedOutcomeNotificationEnabled = model.GuaranteedOutcomeNotificationEnabled;
        entity.ShowOutcomeReasonToCandidates = model.ShowOutcomeReasonToCandidates;
        entity.SlaAlertingEnabled = model.SlaAlertingEnabled;
        entity.AutomationsEnabled = model.AutomationsEnabled;
        entity.RetentionPurgeEnabled = model.RetentionPurgeEnabled;
        entity.IdentityVerificationEnabled = model.IdentityVerificationEnabled;
        entity.FeedbackRemindersEnabled = model.FeedbackRemindersEnabled;
        entity.FeedbackReminderAfterHours = model.FeedbackReminderAfterHours;
        entity.BoardHideClosedAfterDays = model.BoardHideClosedAfterDays;
        entity.BoardCardColorMode = model.BoardCardColorMode;
        entity.BoardCardPills = BoardCardPillRules.ToStored(model.BoardCardPills);
        entity.BlockSubmitWhenCredentialsMissing = model.BlockSubmitWhenCredentialsMissing;
        entity.SubmittalFeedbackHours = model.SubmittalFeedbackHours;
        entity.SubmittalOwnershipDays = model.SubmittalOwnershipDays;
        entity.BlockDuplicateSubmittals = model.BlockDuplicateSubmittals;
        entity.WallboardShowsNames = model.WallboardShowsNames;
        entity.ShowHcssMeasureIds = model.ShowHcssMeasureIds;
        entity.LocalRadiusMiles = model.LocalRadiusMiles;
        entity.LogoUrl = model.LogoUrl;
        entity.PrimaryColorHex = model.PrimaryColorHex;
        entity.Headline = model.Headline;
        entity.CareerSiteDescription = model.CareerSiteDescription;

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }
}
