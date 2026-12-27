using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

/// <summary>
/// Which tickets a caller may see on the board (TIER0-CHUNK2-SPEC.md §7). Moved out of TicketService in Chunk 52a so that
/// TicketService.ListBoard/List and BoardSignalsService.ListSignals share ONE implementation: the signals endpoint must describe
/// exactly the tickets the board returns, no more and no fewer.
///
/// Resolve once per request (it asks the authorization service a fixed number of questions), then <see cref="Apply"/> to as many
/// Ticket queryables as needed.
///
/// 1. Job-scoping: a caller WITHOUT ViewKanbanBoard tenant-wide only reaches the board because a job-scoped grant exists somewhere
///    (RestApi's [HasJobListPermission] lets them through on that basis) - restrict to tickets whose JobId they are actually granted on.
///    A caller WITH the tenant-wide permission is unrestricted here.
/// 2. Confidentiality: regardless of (1), a ticket whose Job is confidential is additionally filtered out unless the caller holds
///    ViewConfidentialJobs tenant-wide or a JobRoleActor grant on that ticket's job specifically.
///
/// Chunk 52c adds a third, board-only rule, <see cref="ApplyAutoHide"/>: closed tickets that have sat in a Hired, Rejected or Withdrawn
/// stage for longer than Company.BoardHideClosedAfterDays disappear from the board and from its card signals. It is a separate step (the
/// board and the signals call it; a plain ticket list does not) so that "who may see this ticket" stays a pure access question.
/// </summary>
public sealed class TicketVisibility
{
    private readonly List<Guid>? _accessibleJobIds;
    private readonly HashSet<Guid>? _grantedConfidentialJobIds;

    private TicketVisibility(List<Guid>? accessibleJobIds, HashSet<Guid>? grantedConfidentialJobIds)
    {
        _accessibleJobIds = accessibleJobIds;
        _grantedConfidentialJobIds = grantedConfidentialJobIds;
    }

    public static async Task<TicketVisibility> Resolve(IJobAuthorizationService jobAuthorizationService, Guid userId)
    {
        List<Guid>? accessibleJobIds = null;
        if (!await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewKanbanBoard))
            accessibleJobIds = await jobAuthorizationService.GetAccessibleJobIds(userId, PermissionConstants.ViewKanbanBoard);

        HashSet<Guid>? grantedJobIds = null;
        if (!await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs))
            grantedJobIds = await jobAuthorizationService.GetJobIdsWithActorGrant(userId);

        return new TicketVisibility(accessibleJobIds, grantedJobIds);
    }

    /// <summary>Convenience for a caller that needs the filter once.</summary>
    public static async Task<IQueryable<TenantDataContext.Entity.Ticket>> Apply(
        IJobAuthorizationService jobAuthorizationService, Guid userId, IQueryable<TenantDataContext.Entity.Ticket> tickets)
        => (await Resolve(jobAuthorizationService, userId)).Apply(tickets);

    /// <summary>The default of Company.BoardHideClosedAfterDays, used when the tenant has no Company row yet.</summary>
    public const int DefaultHideClosedAfterDays = 14;

    /// <summary>The company's "hide closed cards after N days" setting: null means never hide. One query. No Company row means the default.</summary>
    public static async Task<int?> LoadHideClosedAfterDays(TenantDataContextType context)
    {
        var rows = await context.Company.AsNoTracking().Select(x => x.BoardHideClosedAfterDays).Take(1).ToListAsync();
        return rows.Count == 0 ? DefaultHideClosedAfterDays : rows[0];
    }

    /// <summary>Drops the tickets whose stage kind is Hired, Rejected or Withdrawn and that entered that stage more than
    /// <paramref name="hideAfterDays"/> days before <paramref name="nowUtc"/>. Exactly N days is still shown (the rule is "older than N");
    /// OnHold and Active are never hidden, and a null <paramref name="hideAfterDays"/> hides nothing.</summary>
    public static IQueryable<TenantDataContext.Entity.Ticket> ApplyAutoHide(
        IQueryable<TenantDataContext.Entity.Ticket> tickets, int? hideAfterDays, DateTime nowUtc)
    {
        if (hideAfterDays is not { } days)
            return tickets;

        var cutoff = nowUtc.AddDays(-days);
        return tickets.Where(x =>
            (x.CurrentStage!.Kind != StageKindConstants.Hired
                && x.CurrentStage!.Kind != StageKindConstants.Rejected
                && x.CurrentStage!.Kind != StageKindConstants.Withdrawn)
            || x.CurrentStageEnteredAt >= cutoff);
    }

    /// <summary>The same two rules for a list of jobs (Chunk 59b, hotlists): a caller without ViewKanbanBoard tenant-wide sees only the jobs they hold a grant on, and a confidential job only with ViewConfidentialJobs or a grant on it.</summary>
    public IQueryable<TenantDataContext.Entity.Job> ApplyToJobs(IQueryable<TenantDataContext.Entity.Job> jobs)
    {
        if (_accessibleJobIds != null)
        {
            var accessibleJobIds = _accessibleJobIds;
            jobs = jobs.Where(x => accessibleJobIds.Contains(x.Id));
        }

        if (_grantedConfidentialJobIds != null)
        {
            var grantedJobIds = _grantedConfidentialJobIds;
            jobs = jobs.Where(x => !x.IsConfidential || grantedJobIds.Contains(x.Id));
        }

        return jobs;
    }

    public IQueryable<TenantDataContext.Entity.Ticket> Apply(IQueryable<TenantDataContext.Entity.Ticket> tickets)
    {
        if (_accessibleJobIds != null)
        {
            var accessibleJobIds = _accessibleJobIds;
            tickets = tickets.Where(x => accessibleJobIds.Contains(x.JobId));
        }

        if (_grantedConfidentialJobIds != null)
        {
            var grantedJobIds = _grantedConfidentialJobIds;
            tickets = tickets.Where(x => !x.Job!.IsConfidential || grantedJobIds.Contains(x.JobId));
        }

        return tickets;
    }
}
