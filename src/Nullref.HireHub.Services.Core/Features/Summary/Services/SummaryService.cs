using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;
using Nullref.HireHub.Services.Core.Features.Summary.Models;
using Nullref.HireHub.Services.Core.Features.Summary.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Summary.Services;

public interface ISummaryService
{
    /// <summary>The Summary tab of a client: counts for the open jobs at its facilities, the running placements, those ending within 28 days, the credentials required (its open jobs' and its own), and the submittals still waiting for the
    /// client. Limited to what the caller may see (a confidential job the caller cannot see is not counted). 404 for an unknown client.</summary>
    [QueryMethod]
    Task<SummaryModel> GetClient(Guid clientId);

    /// <summary>The same summary for one job. 404 for an unknown job and for a confidential job the caller cannot see.</summary>
    [QueryMethod]
    Task<SummaryModel> GetJob(Guid jobId);
}

/// <summary>
/// The client and job Summary builder (Chunk 57b, AGENCY-WORKFLOW-PLAN.md): ONE implementation for both scopes, so the numbers on a client page and on a job page can never disagree. A fixed number of queries whatever the data.
/// Visibility is the board's: <see cref="TicketVisibility"/> decides which tickets (and so which placements and submittals) the caller may see, and a confidential job is left out unless the caller may see it, exactly as
/// the client list's counts do. Rates, margins and demographic data are never read.
/// </summary>
[ScopedLifetime]
public class SummaryService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService)
    : ServiceBase(serviceConfiguration), ISummaryService
{
    /// <summary>"Today" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateOnly Today() => AssignmentRules.TodayUtc();

    /// <summary>"Now" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateTime NowUtc() => DateTime.UtcNow;

    public async Task<SummaryModel> GetClient(Guid clientId)
    {
        var client = await TenantContext.Client.AsNoTracking().FirstOrDefaultAsync(x => x.Id == clientId);
        client.ThrowIfNotFound(nameof(GetClient));

        var jobs = await TenantContext.Job.AsNoTracking()
            .Where(x => x.FacilityId != null && x.ClientFacility!.ClientId == clientId)
            .Select(x => new JobFacts { Id = x.Id, Title = x.Title, IsOpen = x.IsOpen, IsConfidential = x.IsConfidential, FacilityName = x.ClientFacility!.Name, FacilityId = x.FacilityId, ClientId = x.ClientFacility!.ClientId })
            .ToListAsync();

        return await Build(SummaryScopeConstants.Client, clientId, client!.Name, jobs, onlyOpenJobsForCandidates: true,
            assignments => assignments.Where(a => a.FacilityId != null && a.ClientFacility!.ClientId == clientId));
    }

    public async Task<SummaryModel> GetJob(Guid jobId)
    {
        var job = await TenantContext.Job.AsNoTracking()
            .Where(x => x.Id == jobId)
            .Select(x => new JobFacts { Id = x.Id, Title = x.Title, IsOpen = x.IsOpen, IsConfidential = x.IsConfidential, FacilityName = x.ClientFacility != null ? x.ClientFacility.Name : x.Facility, FacilityId = x.FacilityId, ClientId = x.ClientFacility != null ? x.ClientFacility.ClientId : null })
            .FirstOrDefaultAsync();

        // A confidential job the caller cannot see is a 404, like JobService.Get: its existence is itself hidden.
        if (job != null && job.IsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(UserContextService.UserId, job.Id))
            job = null;
        job.ThrowIfNotFound(nameof(GetJob));

        return await Build(SummaryScopeConstants.Job, jobId, job!.Title, [job], onlyOpenJobsForCandidates: false,
            assignments => assignments.Where(a => a.JobId == jobId));
    }

    private async Task<SummaryModel> Build(
        SummaryScopeConstants scope, Guid scopeId, string name, List<JobFacts> allJobs, bool onlyOpenJobsForCandidates,
        Func<IQueryable<TenantDataContext.Entity.Assignment>, IQueryable<TenantDataContext.Entity.Assignment>> assignmentsInScope)
    {
        var userId = UserContextService.UserId;
        var today = Today();
        var now = NowUtc();

        // Jobs: a confidential one only for someone who may see it (the client list's rule).
        var canViewConfidential = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs);
        var granted = canViewConfidential ? null : await jobAuthorizationService.GetJobIdsWithActorGrant(userId);
        var jobs = allJobs.Where(x => !x.IsConfidential || canViewConfidential || granted!.Contains(x.Id)).ToList();
        var jobIds = jobs.Select(x => x.Id).ToList();
        var openJobs = jobs.Where(x => x.IsOpen).ToList();
        var candidateJobIds = (onlyOpenJobsForCandidates ? openJobs : jobs).Select(x => x.Id).ToList();
        var openJobIds = openJobs.Select(x => x.Id).ToList();

        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);
        var visibleTickets = visibility.Apply(TenantContext.Ticket.AsNoTracking()).Where(t => jobIds.Contains(t.JobId));
        var visibleTicketIds = visibleTickets.Select(t => t.Id);

        // Live candidates, by milestone and by job.
        var live = await visibleTickets
            .Where(t => candidateJobIds.Contains(t.JobId) && t.CurrentStage!.Kind == StageKindConstants.Active)
            .GroupBy(t => new { t.JobId, t.CurrentStage!.Milestone })
            .Select(g => new { g.Key.JobId, g.Key.Milestone, Count = g.Count() })
            .ToListAsync();
        var byStage = SummaryRules.OrderByFunnel(live.Select(x => (x.Milestone, x.Count)));
        var liveByJob = live.GroupBy(x => x.JobId).ToDictionary(g => g.Key, g => g.Sum(x => x.Count));

        // Openings that are approved, still open and unfilled.
        var openingsByJob = (await TenantContext.Opening.AsNoTracking()
                .Where(x => openJobIds.Contains(x.JobId) && x.ApprovalStatus == OpeningApprovalStatusConstants.Approved && x.ClosedAt == null && x.FilledByTicketId == null)
                .GroupBy(x => x.JobId)
                .Select(g => new { JobId = g.Key, Count = g.Count() })
                .ToListAsync())
            .ToDictionary(x => x.JobId, x => x.Count);

        // Credentials required: the open jobs' own, plus the client's and facilities' (Chunk 57c).
        var requiredCredentials = await CountRequiredCredentials(scope, scopeId, jobs, openJobIds);

        // Placements running today on tickets the caller may see.
        var running = assignmentsInScope(TenantContext.Assignment.AsNoTracking())
            .Where(a => a.Status == null && a.StartDate <= today && a.EndDate >= today && visibleTicketIds.Contains(a.TicketId));
        var placementCount = await running.CountAsync();
        var endingSoonCount = await running.Where(a => a.EndDate <= today.AddDays(SummaryRules.EndingSoonDays)).CountAsync();
        var placementRows = await running
            .OrderBy(a => a.EndDate).ThenBy(a => a.Id)
            .Take(SummaryRules.MaxListRows)
            .Select(a => new
            {
                a.Id, a.TicketId, a.CandidateId, a.JobId, a.EndDate,
                First = a.Candidate!.FirstName, Last = a.Candidate!.LastName,
                JobTitle = a.Job!.Title,
                FacilityName = a.ClientFacility != null ? a.ClientFacility.Name : a.Facility,
            })
            .ToListAsync();

        // Submittals still waiting for the client, and the latest activity.
        var scopedSubmittals = TenantContext.Submittal.AsNoTracking().Where(s => visibleTicketIds.Contains(s.TicketId));
        // The no-reply window is the company's setting (Chunk 58b), the same one the Submittals list, My Desk and the automation trigger use.
        var feedbackHours = await SubmittalQueries.FeedbackHours(TenantContext);
        var waitingSince = await SubmittalQueries.Awaiting(scopedSubmittals).Select(s => s.SubmittedAt).ToListAsync();
        var noReplyBefore = SubmittalRules.NoReplyCutoff(now, feedbackHours);
        var lastSubmitted = await scopedSubmittals.Select(s => (DateTime?)s.SubmittedAt).MaxAsync();
        var lastAnswered = await scopedSubmittals.Select(s => s.ClientRespondedAt).MaxAsync();
        var lastMoved = await visibleTickets.Select(t => (DateTime?)t.CurrentStageEnteredAt).MaxAsync();

        var listedJobs = (scope == SummaryScopeConstants.Job ? jobs : openJobs).OrderBy(x => x.Title).ThenBy(x => x.Id).ToList();
        return new SummaryModel
        {
            Scope = scope,
            ScopeId = scopeId,
            Name = name,
            OpenJobCount = openJobs.Count,
            OpenOpeningCount = openingsByJob.Values.Sum(),
            ActiveCandidateCount = byStage.Sum(x => x.Count),
            CandidatesByStage = byStage,
            ActivePlacementCount = placementCount,
            EndingSoonCount = endingSoonCount,
            EndingSoonDays = SummaryRules.EndingSoonDays,
            SubmittalsAwaitingCount = waitingSince.Count,
            SubmittalsNoReplyCount = waitingSince.Count(x => x < noReplyBefore),
            NoReplyAfterHours = feedbackHours,
            RequiredCredentialCount = requiredCredentials,
            LastActivityAt = SummaryRules.Latest(SummaryRules.Latest(lastSubmitted, lastAnswered), lastMoved),
            Jobs = listedJobs.Take(SummaryRules.MaxListRows).Select(x => new SummaryJobModel
            {
                JobId = x.Id,
                Title = x.Title,
                IsOpen = x.IsOpen,
                FacilityName = x.FacilityName,
                OpenOpeningCount = openingsByJob.GetValueOrDefault(x.Id),
                ActiveCandidateCount = liveByJob.GetValueOrDefault(x.Id),
            }).ToList(),
            JobsTruncated = listedJobs.Count > SummaryRules.MaxListRows,
            Placements = placementRows.Select(x => new SummaryPlacementModel
            {
                AssignmentId = x.Id,
                TicketId = x.TicketId,
                CandidateId = x.CandidateId,
                CandidateName = $"{x.First} {x.Last}".Trim(),
                JobId = x.JobId,
                JobTitle = x.JobTitle,
                FacilityName = x.FacilityName,
                EndDate = x.EndDate,
                DaysLeft = x.EndDate.DayNumber - today.DayNumber,
            }).ToList(),
            PlacementsTruncated = placementCount > SummaryRules.MaxListRows,
        };
    }

    /// <summary>
    /// Distinct credential types required (Chunk 57c). A client's Summary counts the types its open jobs require plus every type the client or any of its facilities requires. A job's Summary counts what a clinician
    /// on that job would be asked for: the job's own requirements merged with its client's and facility's (the job's row wins, then the facility's), zero for a job that is not open.
    /// </summary>
    private async Task<int> CountRequiredCredentials(SummaryScopeConstants scope, Guid scopeId, List<JobFacts> jobs, List<Guid> openJobIds)
    {
        if (scope == SummaryScopeConstants.Client)
        {
            var fromJobs = TenantContext.JobCredentialRequirement.AsNoTracking()
                .Where(x => x.IsRequired && openJobIds.Contains(x.JobId))
                .Select(x => x.CredentialTypeId);
            var fromClient = TenantContext.ClientCredentialRequirement.AsNoTracking()
                .Where(x => x.IsRequired && x.ClientId == scopeId)
                .Select(x => x.CredentialTypeId);
            return await fromJobs.Union(fromClient).CountAsync();
        }

        var job = jobs.FirstOrDefault(x => x.Id == scopeId);
        if (job == null || !job.IsOpen)
            return 0;

        var claims = (await TenantContext.JobCredentialRequirement.AsNoTracking()
                .Where(x => x.JobId == job.Id)
                .Select(x => new { x.CredentialTypeId, x.IsRequired })
                .ToListAsync())
            .Select(x => new RequirementClaim(x.CredentialTypeId, x.IsRequired, CredentialRequirementSourceConstants.Job))
            .ToList();
        if (job.ClientId != null)
        {
            var clientRows = await TenantContext.ClientCredentialRequirement.AsNoTracking()
                .Where(x => x.ClientId == job.ClientId && (x.FacilityId == null || x.FacilityId == job.FacilityId))
                .Select(x => new { x.CredentialTypeId, x.IsRequired, IsFacility = x.FacilityId != null })
                .ToListAsync();
            claims.AddRange(clientRows.Select(x => new RequirementClaim(x.CredentialTypeId, x.IsRequired,
                x.IsFacility ? CredentialRequirementSourceConstants.Facility : CredentialRequirementSourceConstants.Client)));
        }

        return CredentialRequirementRules.Merge(claims).Count(x => x.IsRequired);
    }

    private sealed class JobFacts
    {
        public Guid Id { get; init; }
        public string Title { get; init; } = string.Empty;
        public bool IsOpen { get; init; }
        public bool IsConfidential { get; init; }
        public string? FacilityName { get; init; }
        public Guid? FacilityId { get; init; }
        public Guid? ClientId { get; init; }
    }
}
