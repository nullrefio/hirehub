using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Services;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Utilities;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;
using Nullref.HireHub.Services.Core.Features.JobMatch.Models;
using Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;

namespace Nullref.HireHub.Services.Core.Features.JobMatch.Services;

public interface ICandidateJobMatchService
{
    /// <summary>The open, posted jobs of the agency that fit the signed-in candidate's availability and preferences, best first, 25 per page, each with the reasons it matched. A candidate who never filled in their
    /// availability gets an empty page with <c>HasAvailability</c> false.</summary>
    [QueryMethod]
    Task<JobMatchPageModel> List(int page);

    /// <summary>"I'm interested": applies for the job with the profile and resume already on file, through the same service the career site uses (so the new-applicant notification, the chat
    /// notification, the audit entry and the duplicate rules are the normal ones). Idempotent per candidate and job: a live application is returned, never duplicated. A candidate with no resume on file gets a coded
    /// 422 <c>resume_required</c>; a job that asks required questions gets <c>questions_required</c> (apply on the career site); a job that is not open and posted is a 404 (so is one the candidate may not be shown, with no reason).</summary>
    [CommandMethod]
    Task<JobInterestResultModel> Interest(Guid jobId);
}

/// <summary>
/// Job matches for the candidate app (MOBILE-APP-PLAN.md section 6.2, phase 2c). The candidate is identified only by the session (<see cref="CandidateOwnership"/>); the ranking is
/// <see cref="JobMatchRules"/>. The interest call reuses <see cref="IAnonymousApplicationService.Submit"/> rather than a second way to create applications, then relabels the ticket's source
/// <see cref="MobileSource"/> so reports can tell the channel; the Tier-2 integrity heuristics are skipped (the person is signed in through a verified email link and one tap per job is
/// expected), the blocklist and the one-live-application rule are not.
/// </summary>
[ScopedLifetime]
public class CandidateJobMatchService(
    IServiceConfiguration serviceConfiguration,
    ICandidateContextService candidateContext,
    IAnonymousApplicationService applicationService)
    : ServiceBase(serviceConfiguration), ICandidateJobMatchService
{
    public const int PageSize = 25;
    public const int MaxPage = 40;

    /// <summary>The <c>Ticket.Source</c> of an application made with "I'm interested" in the app.</summary>
    public const string MobileSource = "Mobile app";

    public async Task<JobMatchPageModel> List(int page)
    {
        page = Math.Clamp(page, 1, MaxPage);
        var empty = new JobMatchPageModel { Page = page, PageSize = PageSize };

        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId);
        if (email == null)
            return empty;

        var partyId = await MobileSessionEngine.FindCandidatePartyId(TenantContext, email);
        var availability = partyId == null ? null : await TenantContext.CandidateAvailability.AsNoTracking().FirstOrDefaultAsync(x => x.PartyId == partyId);
        if (availability == null)
            return empty;

        // Never tell a candidate why (Chunk 67b, D9): a job at a facility or client they are Do Not Return at is dropped before scoring, silently.
        var jobs = await JobMatchFinder.LoadJobs(TenantContext);
        var barred = await JobMatchFinder.DoNotReturnJobIds(TenantContext, email, jobs);
        var home = await JobMatchFinder.HomePointOf(TenantContext, email);
        var radius = home == null ? null : await GeoSearch.LocalRadius(TenantContext);
        var all = await JobMatchFinder.Find(TenantContext, jobs.Where(x => !barred.Contains(x.Id)).ToList(), availability, email, DateOnly.FromDateTime(DateTime.UtcNow), home: home, localRadiusMiles: radius);
        var pageRows = all.Skip((page - 1) * PageSize).Take(PageSize).ToList();
        return new JobMatchPageModel
        {
            Items = pageRows,
            Page = page,
            PageSize = PageSize,
            HasMore = all.Count > page * PageSize,
            HasAvailability = true,
        };
    }

    public async Task<JobInterestResultModel> Interest(Guid jobId)
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId) ?? throw new ForbiddenException();

        var job = await JobMatchFinder.Candidates(TenantContext).FirstOrDefaultAsync(x => x.Id == jobId)
            ?? throw new EntityNotFoundException(nameof(Interest));

        // Never tell a candidate why (Chunk 67b, D9): a Do Not Return job is the same 404 as a job that is not open.
        if ((await JobMatchFinder.DoNotReturnJobIds(TenantContext, email, [job])).Contains(job.Id))
            throw new EntityNotFoundException(nameof(Interest));

        // Idempotent: a live application of this person for the job is the answer.
        var live = await JobMatchFinder.LiveApplications(TenantContext, email, [jobId]);
        if (live.TryGetValue(jobId, out var existing))
            return new JobInterestResultModel { JobId = jobId, ApplicationId = existing, AlreadyInterested = true };

        var rows = await TenantContext.Candidate.AsNoTracking()
            .Where(x => x.Email != null && x.Email.ToLower() == email)
            .OrderByDescending(x => x.CreatedTimestamp)
            .ToListAsync();
        var profile = rows.FirstOrDefault(x => !string.IsNullOrEmpty(x.ResumeUrl)) ?? rows.FirstOrDefault();
        if (profile == null || string.IsNullOrEmpty(profile.ResumeUrl))
        {
            throw new CodedUnprocessableException("resume_required",
                "Add a resume to your profile before you say you are interested. Upload one when you apply on the agency's career site, or send it to your recruiter.");
        }

        var requiredQuestions = await JobQuestionService.Project(TenantContext.JobCustomField.AsNoTracking().Where(x => x.JobId == jobId)).AnyAsync(x => x.IsRequired);
        if (requiredQuestions)
        {
            throw new CodedUnprocessableException("questions_required",
                "This job asks a few questions first. Please apply for it on the agency's career site.");
        }

        Guid ticketId;
        try
        {
            var ticket = await applicationService.Submit(job.Id, new SubmitApplicationModel
            {
                FirstName = profile.FirstName,
                LastName = profile.LastName,
                Email = profile.Email,
                Phone = profile.Phone,
                ResumeStorageKey = profile.ResumeUrl,
                ResumeFileName = profile.ResumeFileName,
                OptOutOfIntegrityChecks = true,
            });
            ticketId = ticket.Id;
        }
        catch (DuplicateApplicationException)
        {
            // Two taps at once: the other one won, so this is the idempotent answer.
            var again = await JobMatchFinder.LiveApplications(TenantContext, email, [jobId]);
            if (!again.TryGetValue(jobId, out var winner))
                throw;
            return new JobInterestResultModel { JobId = jobId, ApplicationId = winner, AlreadyInterested = true };
        }
        catch (ApplicationBlockedException)
        {
            throw new CodedUnprocessableException("not_accepting", "This agency cannot take an application from you for this job right now.");
        }

        var created = await TenantContext.Ticket.FirstOrDefaultAsync(x => x.Id == ticketId);
        if (created != null && created.Source != MobileSource)
        {
            created.Source = MobileSource;
            await TenantContext.SaveChangesAsync();
        }

        return new JobInterestResultModel { JobId = jobId, ApplicationId = ticketId, AlreadyInterested = false };
    }
}
