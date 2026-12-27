using Nullref.HireHub.Services.Core.Features.Integration.Services;
using Nullref.HireHub.Services.Core.Features.Setup.Models;
using Nullref.HireHub.Services.Core.Features.Tenant.Services;

namespace Nullref.HireHub.Services.Core.Features.Setup.Services;

public interface ISetupService
{
    [QueryMethod]
    Task<SetupStatusModel> GetStatus();
}

/// <summary>
/// The first-run setup status (NEW-FEATURES-PLAN.md Chunk 48), ManageCompanySettings-gated at the controller. Read-only and
/// stateless: each flag is derived from data the rest of the product already keeps, so a user who did a step outside the
/// wizard (or years ago) still sees it done, and there is no wizard state to migrate or get out of step.
/// </summary>
[ScopedLifetime]
public class SetupService(IServiceConfiguration serviceConfiguration, IIntegrationCareerSiteLinks careerSiteLinks)
    : ServiceBase(serviceConfiguration), ISetupService
{
    public async Task<SetupStatusModel> GetStatus()
    {
        var company = await TenantContext.Company.AsNoTracking()
            .Select(x => new { x.LogoUrl, x.Headline })
            .FirstOrDefaultAsync();

        return new SetupStatusModel
        {
            CompanyProfileDone = company != null
                && (!string.IsNullOrWhiteSpace(company.LogoUrl) || !string.IsNullOrWhiteSpace(company.Headline)),
            PipelineReady = await IsPipelineReady(),
            FirstJobCreated = await TenantContext.Job.AsNoTracking().AnyAsync(),
            FirstJobPosted = await TenantContext.Job.AsNoTracking().AnyAsync(x => x.IsPosted),
            TeammateAdded = await TenantContext.UserAccount.AsNoTracking().CountAsync(x => x.IsActive) > 1,
            CareerSiteUrl = await careerSiteLinks.GetSiteUrl(),
        };
    }

    /// <summary>True when the tenant has any pipeline besides the default, or the default no longer matches what
    /// TenantSeedDataService gave it (name, description, active flag, or any stage's name, order, kind, milestone,
    /// selection flag, candidate-facing name or target days).</summary>
    private async Task<bool> IsPipelineReady()
    {
        if (await TenantContext.Pipeline.AsNoTracking().AnyAsync(x => !x.IsDefault))
            return true;

        var defaults = await TenantContext.Pipeline.AsNoTracking()
            .Where(x => x.IsDefault)
            .Select(x => new
            {
                x.Name,
                x.Description,
                x.IsActive,
                Stages = x.Stages.OrderBy(s => s.Ordinal).Select(s => new
                {
                    s.Name,
                    s.CandidateFacingName,
                    s.Kind,
                    s.Milestone,
                    s.IsSelectionProcedure,
                    s.TargetDays,
                }).ToList(),
            })
            .ToListAsync();

        // No default at all is a provisioning bug (PipelineService.GetDefault); treat it as "not set up".
        if (defaults.Count == 0)
            return false;

        var pipeline = defaults[0];
        if (pipeline.Name != DefaultPipelineSeed.Name || pipeline.Description != DefaultPipelineSeed.Description || !pipeline.IsActive)
            return true;
        if (pipeline.Stages.Count != DefaultPipelineSeed.Stages.Count)
            return true;

        for (var i = 0; i < pipeline.Stages.Count; i++)
        {
            var stage = pipeline.Stages[i];
            var seeded = DefaultPipelineSeed.Stages[i];
            if (stage.Name != seeded.Name || stage.CandidateFacingName != seeded.Name || stage.Kind != seeded.Kind
                || stage.Milestone != seeded.Milestone || stage.IsSelectionProcedure != seeded.IsSelection || stage.TargetDays != null)
            {
                return true;
            }
        }

        return false;
    }
}
