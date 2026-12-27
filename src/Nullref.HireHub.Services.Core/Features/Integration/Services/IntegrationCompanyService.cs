using Nullref.HireHub.Services.Core.Features.Integration.Models;

namespace Nullref.HireHub.Services.Core.Features.Integration.Services;

public interface IIntegrationCompanyService
{
    /// <summary>The tenant's public career-site profile, for "Posted by ..." branding.</summary>
    [QueryMethod]
    Task<IntegrationCompanyModel> Get();
}

/// <summary>
/// The company profile of the token's tenant (Chunk 46c, INTEGRATION-API-SPEC.md 6.1): the same public fields as the
/// career site's company endpoint (name, website, logo, colour, headline) plus the career-site URL, and nothing internal.
/// Open to every bound client (it is public information; no postings opt-in is needed).
/// </summary>
[ScopedLifetime]
public class IntegrationCompanyService(IServiceConfiguration serviceConfiguration, IIntegrationCareerSiteLinks careerSiteLinks)
    : ServiceBase(serviceConfiguration), IIntegrationCompanyService
{
    public async Task<IntegrationCompanyModel> Get()
    {
        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
        return new IntegrationCompanyModel
        {
            Name = company?.Name ?? string.Empty,
            Website = company?.Website,
            LogoUrl = company?.LogoUrl,
            PrimaryColorHex = company?.PrimaryColorHex,
            Headline = company?.Headline,
            CareerSiteUrl = await careerSiteLinks.GetSiteUrl(),
        };
    }
}
