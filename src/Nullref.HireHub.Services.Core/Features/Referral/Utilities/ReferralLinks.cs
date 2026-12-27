namespace Nullref.HireHub.Services.Core.Features.Referral.Utilities;

/// <summary>The shareable link of a referral, in the shape the public Angular site routes (<c>careers/:tenantSlug</c> and <c>careers/:tenantSlug/jobs/:jobId</c>); the <c>ref</c> query parameter carries the code.</summary>
public static class ReferralLinks
{
    public const string QueryParameter = "ref";

    /// <param name="siteUrl">The tenant's career site, <c>{PublicSiteBaseUrl}/careers/{slug}</c>; null when the deployment cannot build one.</param>
    public static string? Build(string? siteUrl, Guid? jobId, string code)
        => siteUrl == null ? null : jobId == null ? $"{siteUrl}?{QueryParameter}={code}" : $"{siteUrl}/jobs/{jobId}?{QueryParameter}={code}";
}
