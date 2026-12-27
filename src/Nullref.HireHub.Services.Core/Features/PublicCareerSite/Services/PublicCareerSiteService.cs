using System.Xml.Linq;
using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.PublicCareerSite.Models;
using Nullref.HireHub.Services.Core.Features.PublicCareerSite.Utilities;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.Services.Core.Features.PublicCareerSite.Services;

/// <summary>
/// The anonymous career-site surface (TIER0-CHUNK6-SPEC.md). Unlike every other feature service
/// in this project, this one is reached with no caller at all — PublicTenantResolutionMiddleware
/// resolves the tenant from a URL slug, not a JWT claim, and sets
/// IUserContextService.TenantId the same way the authenticated path does. Because
/// DataContextInstaller's TenantDataContextType registration reads that same
/// IUserContextService.TenantId (transient, resolved fresh on every injection — see
/// DataContextInstaller's own doc comment), this service needs no special wiring at all: it
/// derives from ServiceBase exactly like every other tenant-scoped service and reads
/// TenantContext exactly the same way. (TIER0-CHUNK6-SPEC.md §6 originally specified an explicit
/// tenantId parameter on every method instead — found unnecessary during implementation once it
/// was confirmed the ambient-TenantId mechanism the new middleware plugs into already handles
/// this correctly, so that parameter was dropped; see this project's AGENTS.md.)
///
/// Takes AdminDataContextType directly, same reasoning ServiceBase's own doc comment gives for
/// UserAccountService: GetFeedXml needs the tenant's public Slug to build each job's &lt;url&gt;,
/// and Slug lives on the Admin-DB Tenant row, not anywhere in the tenant schema.
///
/// Every method here filters to Job.IsPosted &amp;&amp; Job.IsOpen &amp;&amp; !Job.IsConfidential
/// (TIER0-CHUNK6-SPEC.md §0 Decision 4) and projects to the public-only models in this feature's
/// Models/ folder — never JobModel/CompanyModel, which carry internal fields.
/// </summary>
public interface IPublicCareerSiteService
{
    [QueryMethod]
    Task<ListItemsModel<PublicJobModel>> ListJobs();
    [QueryMethod]
    Task<PublicJobDetailModel> GetJob(Guid jobId);
    [QueryMethod]
    Task<PublicCompanyModel> GetCompany();

    /// <summary>Indeed's de facto standard job-feed XML schema (TIER0-CHUNK6-SPEC.md §0
    /// Decision 8) — the one thing every job-board aggregator (Indeed, and LinkedIn/ZipRecruiter
    /// via their own aggregator pipelines) can pull without a partner integration.</summary>
    [QueryMethod]
    Task<string> GetFeedXml();
}

[ScopedLifetime]
public class PublicCareerSiteService(IServiceConfiguration serviceConfiguration, AdminDataContextType adminContext, IConfiguration configuration)
    : ServiceBase(serviceConfiguration), IPublicCareerSiteService
{
    public async Task<ListItemsModel<PublicJobModel>> ListJobs()
    {
        return new ListItemsModel<PublicJobModel>
        {
            Items = await VisibleJobsQuery()
            .OrderByDescending(x => x.PostedAt)
            .Select(x => new PublicJobModel
            {
                Id = x.Id,
                Title = x.Title,
                Location = x.Location,
                PostedAt = x.PostedAt,
                Specialty = x.Specialty,
                Facility = x.Facility,
                Summary = x.Summary,
                EmploymentType = x.EmploymentType,
                StartDate = x.StartDate,
                DurationWeeks = x.DurationWeeks,
                Shift = x.Shift,
                ExternalUrl = x.ExternalUrl,
                ExternalSourceLabel = x.ExternalUrl == null ? null : x.IntegrationClient!.SourceLabel,
                CompensationMin = x.CompensationMin,
                CompensationMax = x.CompensationMax,
                CompensationCurrency = x.CompensationCurrency,
                CompensationPeriod = x.CompensationPeriod,
            })
            .ToListAsync()
        };
    }

    public async Task<PublicJobDetailModel> GetJob(Guid jobId)
    {
        // Deliberately the same "not found" shape for a nonexistent job, an unposted job, a
        // closed job, and a confidential job — never distinguishing which, same reasoning
        // TicketService.Get already uses for a confidential job it 404s rather than 403s
        // (TIER0-CHUNK2-SPEC.md).
        return await VisibleJobsQuery()
            .Where(x => x.Id == jobId)
            .Select(x => new PublicJobDetailModel
            {
                Id = x.Id,
                Title = x.Title,
                Location = x.Location,
                Description = x.Description,
                PostedAt = x.PostedAt,
                Specialty = x.Specialty,
                Facility = x.Facility,
                Summary = x.Summary,
                EmploymentType = x.EmploymentType,
                StartDate = x.StartDate,
                DurationWeeks = x.DurationWeeks,
                Shift = x.Shift,
                ExternalUrl = x.ExternalUrl,
                ExternalSourceLabel = x.ExternalUrl == null ? null : x.IntegrationClient!.SourceLabel,
                CompensationMin = x.CompensationMin,
                CompensationMax = x.CompensationMax,
                CompensationCurrency = x.CompensationCurrency,
                CompensationPeriod = x.CompensationPeriod,
            })
            .FirstOrDefaultAsync()
            .ThrowIfNotFoundAsync(nameof(GetJob));
    }

    public async Task<PublicCompanyModel> GetCompany()
    {
        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
        return new PublicCompanyModel
        {
            Name = company?.Name ?? string.Empty,
            Website = company?.Website,
            LogoUrl = company?.LogoUrl,
            PrimaryColorHex = company?.PrimaryColorHex,
            Headline = company?.Headline,
            CareerSiteDescription = company?.CareerSiteDescription,
        };
    }

    public async Task<string> GetFeedXml()
    {
        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
        var companyName = company?.Name ?? string.Empty;

        var slug = await adminContext.Tenant.AsNoTracking()
            .Where(x => x.Id == UserContextService.TenantId)
            .Select(x => x.Slug)
            .FirstOrDefaultAsync() ?? string.Empty;

        var jobs = await VisibleJobsQuery()
            .OrderByDescending(x => x.PostedAt)
            .Select(x => new
            {
                x.Id,
                x.Title,
                x.Location,
                x.Description,
                x.PostedAt,
                x.ExternalUrl,
                x.CompensationMin,
                x.CompensationMax,
                x.CompensationCurrency,
                x.CompensationPeriod,
            })
            .ToListAsync();

        // "PublicSiteBaseUrl" is a new, single configuration key (TIER0-CHUNK6-SPEC.md §6) — no
        // base externally-visible URL was already configured anywhere in this repo to reuse.
        var baseUrl = configuration["PublicSiteBaseUrl"]?.TrimEnd('/') ?? string.Empty;

        var source = new XElement("source",
            new XElement("publisher", companyName),
            jobs.Select(job => new XElement("job",
                new XElement("title", job.Title),
                new XElement("date", (job.PostedAt ?? DateTime.UtcNow).ToString("r")),
                new XElement("referencenumber", job.Id.ToString()),
                // Chunk 46c: an externally applied job's listing points at the client's own posting page.
                new XElement("url", job.ExternalUrl ?? $"{baseUrl}/careers/{slug}/jobs/{job.Id}"),
                new XElement("company", companyName),
                // Location is free text (TIER0-CHUNK6-SPEC.md §0 Decision 5, no separate
                // city/state/country dimensions exist) — the whole value goes in <city>, and
                // <state>/<country> are left out rather than guessed at by splitting a string
                // with no guaranteed shape.
                new XElement("city", job.Location ?? string.Empty),
                new XElement("description", job.Description ?? string.Empty),
                // TIER0-CHUNK23-SPEC.md §0 Decision 11 — optional, present only when the
                // range is fully set (never partially, per Decision 6), matching every other
                // optional element in this feed.
                job.CompensationMin.HasValue && job.CompensationMax.HasValue && job.CompensationCurrency != null && job.CompensationPeriod.HasValue
                    ? new XElement("salary", FormatSalary(job.CompensationMin.Value, job.CompensationMax.Value, job.CompensationCurrency, job.CompensationPeriod.Value))
                    : null)));

        return new XDocument(source).ToString();
    }

    // TIER0-CHUNK23-SPEC.md §0 Decision 11 — a free-text, best-effort value, the same "no
    // strict internal schema, no guessed structure" precedent this feed already uses for <city>
    // (raw, unsplit Location). Not validated or certified against any specific aggregator's own
    // salary schema (Known Gap, TIER0-CHUNK23-SPEC.md §1). Kept as a private local helper, not
    // a new public utility — this method is its only consumer.
    private static string FormatSalary(decimal min, decimal max, string currency, CompensationPeriodConstants period)
    {
        var periodText = period switch
        {
            CompensationPeriodConstants.Hourly => "per hour",
            CompensationPeriodConstants.Daily => "per day",
            CompensationPeriodConstants.Weekly => "per week",
            _ => "per year",
        };
        return $"{min:N0} - {max:N0} {currency} {periodText}";
    }

    // Factored into PublicJobVisibility (TIER0-CHUNK7-SPEC.md §7) once
    // AnonymousApplicationService needed the exact same predicate — the first real duplication
    // of this specific rule.
    private IQueryable<TenantDataContext.Entity.Job> VisibleJobsQuery()
        => TenantContext.Job.AsNoTracking().Where(PublicJobVisibility.IsVisible);
}
