using Microsoft.Extensions.Configuration;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.Services.Core.Features.Integration.Services;

public interface IIntegrationCareerSiteLinks
{
    /// <summary>The tenant's career site, <c>{PublicSiteBaseUrl}/careers/{slug}</c>, or null when the deployment has no
    /// <c>PublicSiteBaseUrl</c> or the tenant has no slug (a board needs an absolute URL, so a relative one is never
    /// returned). Read once per request.</summary>
    Task<string?> GetSiteUrl();

    /// <summary>A job's page on the career site (<c>{site}/jobs/{jobId}</c>), null when <paramref name="siteUrl"/> is.</summary>
    string? JobUrl(string? siteUrl, Guid jobId);
}

/// <summary>
/// Builds the career-site links the IntegrationApi returns, with the same URL shape as the Indeed feed
/// (<c>PublicCareerSiteService.GetFeedXml</c>) and the candidate-hub links. The slug lives on the ADMIN-database tenant
/// row, hence the explicit <see cref="AdminDataContextType"/> dependency (like PublicCareerSiteService).
/// Plain lookup service: no CQRS attributes.
/// </summary>
[ScopedLifetime]
public class IntegrationCareerSiteLinks(IServiceConfiguration serviceConfiguration, AdminDataContextType adminContext, IConfiguration configuration)
    : ServiceBase(serviceConfiguration), IIntegrationCareerSiteLinks
{
    private Task<string?>? _siteUrl;

    public Task<string?> GetSiteUrl() => _siteUrl ??= Load();

    public string? JobUrl(string? siteUrl, Guid jobId) => siteUrl == null ? null : $"{siteUrl}/jobs/{jobId}";

    private async Task<string?> Load()
    {
        var baseUrl = configuration["PublicSiteBaseUrl"]?.Trim().TrimEnd('/');
        if (string.IsNullOrEmpty(baseUrl))
            return null;

        var slug = await adminContext.Tenant.AsNoTracking()
            .Where(x => x.Id == UserContextService.TenantId)
            .Select(x => x.Slug)
            .FirstOrDefaultAsync();

        return string.IsNullOrWhiteSpace(slug) ? null : $"{baseUrl}/careers/{slug}";
    }
}
