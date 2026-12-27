using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Utilities;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;
using Nullref.HireHub.Services.Core.Features.PublicCareerSite.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Integration.Services;

public interface IIntegrationPostingService
{
    /// <summary>The publicly visible jobs (feed for syndication). With <c>updatedSince</c> it also returns jobs changed
    /// since then that were posted once and no longer are, as tombstones (<c>isAvailable: false</c>).</summary>
    [QueryMethod]
    Task<IntegrationFeedModel<IntegrationPostingModel>> List(ListIntegrationPostingsModel query);

    /// <summary>One publicly visible posting with its description; anything else: 404 <c>job_not_found</c>.</summary>
    [QueryMethod]
    Task<IntegrationPostingModel> Get(Guid id);

    /// <summary>The posting's screener questions, ordered, without the confidential fields.</summary>
    [QueryMethod]
    Task<List<IntegrationQuestionModel>> GetQuestions(Guid id);
}

/// <summary>
/// HireHub-published jobs, read-only (Chunk 46c, INTEGRATION-API-SPEC.md 6.3). Opt-in per client (owner decision
/// 2026-09-29): a client whose <c>CanReadPostings</c> is off gets 403 <c>postings_not_enabled</c> on every call; a client
/// that has it sees every publicly visible job (<c>IsPosted &amp;&amp; IsOpen &amp;&amp; !IsConfidential</c>, the same
/// <see cref="PublicJobVisibility"/> rule as the career site and the Indeed feed), including other clients' and
/// HireHub's own. <c>ownedByYou</c> and <c>externalId</c> are set only for the caller's own jobs, so no other client's
/// external id is ever exposed. Confidential jobs never appear, not even as tombstones.
/// </summary>
[ScopedLifetime]
public class IntegrationPostingService(
    IServiceConfiguration serviceConfiguration,
    IIntegrationClientContextService clientContext,
    IIntegrationCareerSiteLinks careerSiteLinks)
    : ServiceBase(serviceConfiguration), IIntegrationPostingService
{
    public async Task<IntegrationFeedModel<IntegrationPostingModel>> List(ListIntegrationPostingsModel query)
    {
        var clientId = RequirePostingsEnabled();
        query.Validate();

        var since = query.UpdatedSinceUtc;
        var jobs = TenantContext.Job.AsNoTracking().Where(x => !x.IsConfidential);

        // Without updatedSince: what is available now. With it: everything changed since then that was ever posted
        // (PostedAt is set by the first Posted event and never cleared), available or not: the unavailable ones are the
        // tombstones a board needs to take a listing down. A job never posted is not something a board can have listed.
        jobs = since.HasValue
            ? jobs.Where(x => x.ModifiedTimestamp >= since.Value && x.PostedAt != null)
            : jobs.Where(PublicJobVisibility.IsVisible);

        var total = await jobs.CountAsync();
        var page = await jobs
            .OrderBy(x => x.ModifiedTimestamp).ThenBy(x => x.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .ToListAsync();

        var withQuestions = await JobIdsWithQuestions(page.Select(x => x.Id).ToList());
        var siteUrl = await careerSiteLinks.GetSiteUrl();

        var items = page.Select(x => ToModel(x, clientId, siteUrl, withQuestions.Contains(x.Id), includeDescription: false)).ToList();

        return new IntegrationFeedModel<IntegrationPostingModel>
        {
            Items = items,
            Page = query.Page,
            PageSize = query.PageSize,
            TotalItems = total,
            HasMore = (long)query.Page * query.PageSize < total,
            NextUpdatedSince = page.Count > 0 ? page.Max(x => x.ModifiedTimestamp).AsUtc() : since,
        };
    }

    public async Task<IntegrationPostingModel> Get(Guid id)
    {
        var clientId = RequirePostingsEnabled();
        var job = await FindVisible(id);
        var withQuestions = await JobIdsWithQuestions([id]);
        return ToModel(job, clientId, await careerSiteLinks.GetSiteUrl(), withQuestions.Contains(id), includeDescription: true);
    }

    public async Task<List<IntegrationQuestionModel>> GetQuestions(Guid id)
    {
        RequirePostingsEnabled();
        await FindVisible(id);

        // Same rules as the public questions endpoint (IsRequiredOverride ?? IsRequired), minus confidential fields.
        // Id is the custom field id: it is the key of an application's "answers".
        return await TenantContext.JobCustomField.AsNoTracking()
            .Where(x => x.JobId == id && !x.CustomField!.IsConfidential)
            .OrderBy(x => x.DisplayOrder)
            .Select(x => new IntegrationQuestionModel
            {
                Id = x.CustomFieldId,
                Label = x.CustomField!.Name,
                Type = x.CustomField!.Type,
                IsRequired = x.IsRequiredOverride ?? x.CustomField!.IsRequired,
                GhostText = x.CustomField!.GhostText,
                DisplayOrder = x.DisplayOrder,
            })
            .ToListAsync();
    }

    /// <summary>The caller's client id, after the opt-in check (403 <c>postings_not_enabled</c> when off).</summary>
    private Guid RequirePostingsEnabled()
    {
        if (!clientContext.HasClient)
            throw new InvalidOperationException("No integration client is bound to this request.");

        if (!clientContext.CanReadPostings)
        {
            throw new CodedForbiddenException("postings_not_enabled",
                "Reading HireHub's postings is not enabled for this integration client. Ask the account's administrator to enable it.");
        }

        return clientContext.ClientId!.Value;
    }

    /// <summary>A publicly visible job, or 404 <c>job_not_found</c>: the same answer for an unknown, unposted, closed and
    /// confidential job.</summary>
    private async Task<TenantDataContext.Entity.Job> FindVisible(Guid id)
        => await TenantContext.Job.AsNoTracking().Where(PublicJobVisibility.IsVisible).FirstOrDefaultAsync(x => x.Id == id)
           ?? throw new CodedNotFoundException("job_not_found", "No posting with this id is available.");

    private async Task<HashSet<Guid>> JobIdsWithQuestions(IReadOnlyCollection<Guid> jobIds)
    {
        if (jobIds.Count == 0)
            return [];

        var ids = jobIds.ToList();
        return (await TenantContext.JobCustomField.AsNoTracking()
                .Where(x => ids.Contains(x.JobId) && !x.CustomField!.IsConfidential)
                .Select(x => x.JobId)
                .Distinct()
                .ToListAsync())
            .ToHashSet();
    }

    private static IntegrationPostingModel ToModel(TenantDataContext.Entity.Job job, Guid clientId, string? siteUrl, bool hasQuestions, bool includeDescription)
    {
        var owned = job.IntegrationClientId == clientId;
        var available = job.IsPosted && job.IsOpen && !job.IsConfidential;

        var model = new IntegrationPostingModel
        {
            Id = job.Id,
            IsAvailable = available,
            OwnedByYou = owned,
            ExternalId = owned ? job.ExternalId : null,
            UpdatedAt = job.ModifiedTimestamp.AsUtc(),
        };

        if (!available)
            return model;   // a tombstone: id (and the cursor) only

        model.Title = job.Title;
        model.Summary = job.Summary;
        model.Description = includeDescription ? job.Description : null;
        model.Location = job.Location;
        model.Specialty = job.Specialty;
        model.Facility = job.Facility;
        model.EmploymentType = job.EmploymentType;
        model.StartDate = job.StartDate.ToDateOnly();
        model.DurationWeeks = job.DurationWeeks;
        model.Shift = job.Shift;
        model.Compensation = IntegrationExtensions.ToCompensation(job.CompensationMin, job.CompensationMax, job.CompensationCurrency, job.CompensationPeriod);
        model.PostedAt = job.PostedAt?.AsUtc();
        model.CareerSiteUrl = siteUrl == null ? null : $"{siteUrl}/jobs/{job.Id}";
        model.ExternalUrl = job.ExternalUrl;
        model.HasQuestions = hasQuestions;
        return model;
    }
}
