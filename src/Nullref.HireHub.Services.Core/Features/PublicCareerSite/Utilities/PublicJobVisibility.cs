using System.Linq.Expressions;

namespace Nullref.HireHub.Services.Core.Features.PublicCareerSite.Utilities;

/// <summary>The one place the "is this Job publicly visible" rule lives (TIER0-CHUNK6-SPEC.md §0
/// Decision 4, restated by TIER0-CHUNK7-SPEC.md §7): IsPosted &amp;&amp; IsOpen &amp;&amp;
/// !IsConfidential, no exceptions — an anonymous visitor has no permission grant to carve one out
/// for. Factored out here, rather than duplicated, once a second caller
/// (AnonymousApplicationService) needed the exact same check PublicCareerSiteService.
/// VisibleJobsQuery already had — the first real duplication of this specific rule.</summary>
public static class PublicJobVisibility
{
    public static readonly Expression<Func<TenantDataContext.Entity.Job, bool>> IsVisible =
        x => x.IsPosted && x.IsOpen && !x.IsConfidential;
}
