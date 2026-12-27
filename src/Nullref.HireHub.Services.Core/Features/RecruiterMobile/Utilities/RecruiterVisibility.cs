using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Utilities;

/// <summary>
/// Which tickets and candidates the signed-in recruiter may see through the candidate-oriented routes (search, card, timeline, resume). It is the web's
/// rule, resolved once per request: a caller with <c>ViewCandidates</c> tenant-wide sees every candidate; a caller who only holds it through a
/// <c>JobRoleActor</c> grant (a hiring manager, an interviewer) sees the tickets on those jobs, plus tickets assigned to them, and the candidates who have
/// one. On top of that a ticket of a confidential job is hidden unless the caller holds <c>ViewConfidentialJobs</c> or an actor grant on that job
/// (<see cref="Ticket.Utilities.TicketVisibility"/> applies the same layer to the board).
/// </summary>
internal sealed class RecruiterVisibility
{
    private readonly Guid _userId;
    private readonly bool _viewsAllCandidates;
    private readonly List<Guid> _candidateJobIds;
    private readonly bool _seesAllConfidential;
    private readonly HashSet<Guid> _grantedJobIds;

    private RecruiterVisibility(Guid userId, bool viewsAllCandidates, List<Guid> candidateJobIds, bool seesAllConfidential, HashSet<Guid> grantedJobIds)
    {
        _userId = userId;
        _viewsAllCandidates = viewsAllCandidates;
        _candidateJobIds = candidateJobIds;
        _seesAllConfidential = seesAllConfidential;
        _grantedJobIds = grantedJobIds;
    }

    /// <param name="permissions">The caller's effective (tenant-wide) permissions, already resolved by the caller so they are asked for once.</param>
    public static async Task<RecruiterVisibility> Resolve(IJobAuthorizationService jobAuthorizationService, Guid userId, HashSet<PermissionConstants> permissions)
    {
        var viewsAll = permissions.Contains(PermissionConstants.ViewCandidates);
        var jobIds = viewsAll ? [] : await jobAuthorizationService.GetAccessibleJobIds(userId, PermissionConstants.ViewCandidates);
        var seesAllConfidential = permissions.Contains(PermissionConstants.ViewConfidentialJobs);
        var granted = seesAllConfidential ? [] : await jobAuthorizationService.GetJobIdsWithActorGrant(userId);
        return new RecruiterVisibility(userId, viewsAll, jobIds, seesAllConfidential, granted);
    }

    /// <summary>False for a caller who may only see candidates through job grants.</summary>
    public bool ViewsAllCandidates => _viewsAllCandidates;

    /// <summary>The tickets the caller may see.</summary>
    public IQueryable<TenantEntity.Ticket> Tickets(IQueryable<TenantEntity.Ticket> tickets)
    {
        if (!_viewsAllCandidates)
        {
            var jobIds = _candidateJobIds;
            var me = _userId;
            tickets = tickets.Where(x => jobIds.Contains(x.JobId) || x.AssignedToUserId == me);
        }

        if (!_seesAllConfidential)
        {
            var granted = _grantedJobIds;
            tickets = tickets.Where(x => !x.Job!.IsConfidential || granted.Contains(x.JobId));
        }

        return tickets;
    }

    /// <summary>The candidates the caller may open: everyone for a tenant-wide viewer, otherwise the candidates with a ticket the caller may see.</summary>
    public IQueryable<TenantEntity.Candidate> Candidates(IQueryable<TenantEntity.Candidate> candidates, IQueryable<TenantEntity.Ticket> allTickets)
    {
        if (_viewsAllCandidates)
            return candidates;

        var visible = Tickets(allTickets);
        return candidates.Where(x => visible.Any(t => t.CandidateId == x.Id));
    }
}
