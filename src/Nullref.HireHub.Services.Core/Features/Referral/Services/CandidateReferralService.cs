using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Utilities;
using Nullref.HireHub.Services.Core.Features.Integration.Services;
using Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using Nullref.HireHub.Services.Core.Features.Referral.Models;
using Nullref.HireHub.Services.Core.Features.Referral.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Referral.Services;

public interface ICandidateReferralService
{
    /// <summary>Makes a referral link for the signed-in candidate: to one open, posted job or to the whole career site, optionally with a hint of who it is for. Idempotent: asking again for the same job and hint while the
    /// link is unused returns the same link. Refused (coded 422) when the hint is the candidate's own address (<c>self_referral</c>), when they already made <see cref="CandidateReferralService.DailyLimit"/> links in 24 hours
    /// (<c>referral_limit</c>) or when the deployment has no public site address (<c>career_site_unavailable</c>); a job that is not open and posted is a 404.</summary>
    [CommandMethod]
    Task<CandidateReferralModel> Create(CreateCandidateReferralModel model);

    /// <summary>The signed-in candidate's referrals, newest first (at most <see cref="CandidateReferralService.MaxItems"/>), each with its link and status. A referral whose application has been hired is shown Hired even before
    /// the background reconciliation has recorded it.</summary>
    [QueryMethod]
    Task<CandidateReferralListModel> List();
}

/// <summary>
/// The candidate side of referrals (MOBILE-APP-PLAN.md section 11 phase 3). The referrer is identified only by the session (<see cref="CandidateOwnership"/>), found as their Party, and only ever sees their own rows. The code is
/// <see cref="ReferralCodes.Generate"/>; creation is rate limited by count (a host-level per-address limit sits in front of it). What happens to a link afterwards is <see cref="IReferralTrackingService"/>'s.
/// </summary>
[ScopedLifetime]
public class CandidateReferralService(
    IServiceConfiguration serviceConfiguration,
    ICandidateContextService candidateContext,
    IIntegrationCareerSiteLinks siteLinks)
    : ServiceBase(serviceConfiguration), ICandidateReferralService
{
    /// <summary>At most this many links per candidate per rolling 24 hours (reusing an unused link does not count).</summary>
    public const int DailyLimit = 20;

    public const int MaxItems = 100;

    private const int CodeAttempts = 5;

    public async Task<CandidateReferralModel> Create(CreateCandidateReferralModel model)
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId) ?? throw new ForbiddenException();
        model.Validate();

        var hint = string.IsNullOrWhiteSpace(model.ReferredEmail) ? null : model.ReferredEmail.Trim().ToLowerInvariant();
        if (hint == email)
            throw new CodedUnprocessableException("self_referral", "You cannot refer yourself.");

        string? jobTitle = null;
        if (model.JobId != null)
        {
            jobTitle = await JobMatchFinder.Candidates(TenantContext).Where(x => x.Id == model.JobId).Select(x => x.Title).FirstOrDefaultAsync()
                ?? throw new EntityNotFoundException(nameof(Create));
        }

        var siteUrl = await siteLinks.GetSiteUrl()
            ?? throw new CodedUnprocessableException("career_site_unavailable", "Referral links are not available for this agency yet.");

        var partyId = await MobileSessionEngine.GetOrCreateCandidatePartyId(TenantContext, email);

        // The same unused link again: hand it back rather than a second code.
        var unused = await TenantContext.Referral
            .Where(x => x.ReferrerPartyId == partyId && x.TicketId == null && x.JobId == model.JobId && x.ReferredEmail == hint
                && (x.Status == ReferralStatusConstants.Created || x.Status == ReferralStatusConstants.Opened))
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync();
        if (unused != null)
            return ToModel(unused, jobTitle, siteUrl, unused.Status);

        var now = DateTime.UtcNow;
        var recent = await TenantContext.Referral.CountAsync(x => x.ReferrerPartyId == partyId && x.CreatedAt > now.AddDays(-1));
        if (recent >= DailyLimit)
            throw new CodedUnprocessableException("referral_limit", "You have made a lot of referral links today. Try again tomorrow.");

        var entity = new TenantEntity.Referral
        {
            ReferrerPartyId = partyId,
            JobId = model.JobId,
            ReferredEmail = hint,
            Status = ReferralStatusConstants.Created,
            CreatedAt = now,
            StatusChangedAt = now,
        };

        for (var attempt = 1; ; attempt++)
        {
            entity.Code = ReferralCodes.Generate();
            TenantContext.Referral.Add(entity);
            try
            {
                await TenantContext.SaveChangesAsync();
                break;
            }
            catch (DbUpdateException) when (attempt < CodeAttempts)
            {
                // The (astronomically unlikely) duplicate code: draw another.
                TenantContext.Entry(entity).State = EntityState.Detached;
            }
        }

        return ToModel(entity, jobTitle, siteUrl, entity.Status);
    }

    public async Task<CandidateReferralListModel> List()
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId);
        var partyId = email == null ? null : await MobileSessionEngine.FindCandidatePartyId(TenantContext, email);
        if (partyId == null)
            return new CandidateReferralListModel();

        var rows = await TenantContext.Referral.AsNoTracking()
            .Where(x => x.ReferrerPartyId == partyId)
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Take(MaxItems)
            .Select(x => new
            {
                Entity = x,
                JobTitle = x.Job == null ? null : x.Job.Title,
                TicketHired = x.TicketId != null && x.Ticket!.CurrentStage!.Kind == StageKindConstants.Hired,
            })
            .ToListAsync();

        var siteUrl = await siteLinks.GetSiteUrl();
        return new CandidateReferralListModel
        {
            Items = rows.Select(x => ToModel(
                x.Entity, x.JobTitle, siteUrl,
                x.Entity.Status == ReferralStatusConstants.Applied && x.TicketHired ? ReferralStatusConstants.Hired : x.Entity.Status)).ToList(),
        };
    }

    private static CandidateReferralModel ToModel(TenantEntity.Referral entity, string? jobTitle, string? siteUrl, ReferralStatusConstants status) => new()
    {
        Id = entity.Id,
        Code = entity.Code,
        Url = ReferralLinks.Build(siteUrl, entity.JobId, entity.Code),
        JobId = entity.JobId,
        JobTitle = jobTitle,
        ReferredEmail = entity.ReferredEmail,
        Status = status,
        CreatedAt = entity.CreatedAt,
        StatusChangedAt = entity.StatusChangedAt,
    };
}
