using System.Text.RegularExpressions;

namespace Nullref.HireHub.Services.Core.Features.Tenant.Utilities;

/// <summary>
/// Generates the URL-safe base a Tenant's public Slug is built from (TIER0-CHUNK6-SPEC.md §3).
/// The base alone is not guaranteed unique — TenantProvisioningService.CreateTenant appends
/// "-2"/"-3"/... against a live uniqueness check, since only it can see every existing Slug.
/// </summary>
public static class SlugGenerator
{
    private static readonly Regex NonSlugCharacters = new("[^a-z0-9]+", RegexOptions.Compiled);

    /// <summary>Lowercases <paramref name="value"/>, strips anything outside [a-z0-9], collapses
    /// runs of stripped characters to a single "-", trims leading/trailing "-", and truncates to
    /// <paramref name="maxLength"/> (leaving the caller room to append a collision suffix).
    /// Falls back to "tenant" when nothing alphanumeric survives (e.g. an entirely non-ASCII
    /// CompanyName) — an empty Slug is never a valid outcome.</summary>
    public static string Base(string value, int maxLength)
    {
        var lowered = (value ?? string.Empty).Trim().ToLowerInvariant();
        var slug = NonSlugCharacters.Replace(lowered, "-").Trim('-');

        if (string.IsNullOrEmpty(slug))
            slug = "tenant";

        return slug.Length > maxLength ? slug[..maxLength].Trim('-') : slug;
    }

    /// <summary>Appends "-{suffix}" to <paramref name="baseSlug"/>, truncating the base (not the
    /// suffix) so the combined result still fits <paramref name="maxLength"/>.</summary>
    public static string WithSuffix(string baseSlug, int suffix, int maxLength)
    {
        var suffixText = $"-{suffix}";
        var allowedBaseLength = Math.Max(1, maxLength - suffixText.Length);
        var truncatedBase = baseSlug.Length > allowedBaseLength ? baseSlug[..allowedBaseLength].TrimEnd('-') : baseSlug;
        return truncatedBase + suffixText;
    }
}
