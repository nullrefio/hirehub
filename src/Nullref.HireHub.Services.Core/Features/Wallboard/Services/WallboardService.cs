using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Desk.Utilities;
using Nullref.HireHub.Services.Core.Features.Queue.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using Nullref.HireHub.Services.Core.Features.Wallboard.Models;
using Nullref.HireHub.Services.Core.Features.Wallboard.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Wallboard.Services;

public interface IWallboardService
{
    /// <summary>The TV wallboard (Chunk 63e): this week's counts for the whole agency, the recruiter leaderboard, this week's starts, today's submittals and the work queue counts. <paramref name="timeZone"/> is the screen's
    /// IANA zone, used only to decide where the Monday-to-Sunday week and "today" start; unknown or missing means UTC. Needs a signed-in user and no permission: it is counts and staff names only. Confidential jobs the caller
    /// may not see are left out; a candidate's name appears only when <c>Company.WallboardShowsNames</c> is on and the caller may read candidates; never a rate, spread or demographic field.</summary>
    [QueryMethod]
    Task<WallboardModel> Get(string? timeZone = null);

    Task<WallboardModel> GetAt(DateTime nowUtc, string? timeZone = null);

    /// <summary>The kiosk wallboard (Chunk 63e follow-up): the SAME numbers as <see cref="GetAt"/>, built for a screen with no signed-in user. Not a query method (never REST-callable); only <c>IWallboardKioskService</c> calls it, after it
    /// has verified the company's kiosk token. Visibility is the minimum: every ticket except those of confidential jobs, and the work queue counts of the five queues that are not about the clinician (no Credentials expiring, no Ending soon, no pinned
    /// views); a candidate's name appears exactly when <c>Company.WallboardShowsNames</c> is on (there is no signed-in user whose ViewCandidates could narrow it, so the company switch alone decides); never a rate, spread or demographic field.</summary>
    Task<WallboardModel> GetForKioskAt(DateTime nowUtc, string? timeZone = null);
}

/// <summary>
/// The wallboard (Chunk 63e). It counts exactly like My Desk (<see cref="DeskRules.StepReached"/>, the first entry of a ticket into each step) but for every ticket the caller may see rather than only their own, and credits each
/// to <see cref="WallboardRules.CreditedTo"/>. A fixed number of queries whatever the data: one per number (four), one for the tickets' details, one for the staff names, three for the placement map (Chunk 68d: assignments, open orders, facilities), and the queue counts. Read only.
/// </summary>
[ScopedLifetime]
public class WallboardService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    IUserAccountService userAccountService,
    IQueueService queueService)
    : ServiceBase(serviceConfiguration), IWallboardService
{
    public const int LeaderboardSize = 10;
    public const int ListSize = 12;

    /// <summary>The most first-entries read per number for the week (a tenant does not start thousands in a week).</summary>
    private const int RowCap = 5000;

    public Task<WallboardModel> Get(string? timeZone = null) => GetAt(DateTime.UtcNow, timeZone);

    public async Task<WallboardModel> GetAt(DateTime nowUtc, string? timeZone = null)
    {
        var userId = UserContextService.UserId;

        var permissions = await userAccountService.GetEffectivePermissions(userId);
        var allowNames = await TenantContext.Company.AsNoTracking().Select(x => x.WallboardShowsNames).FirstOrDefaultAsync();
        var showsNames = allowNames && permissions.Contains(PermissionConstants.ViewCandidates);

        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);
        var openings = await OpeningVisibility.Apply(TenantContext, jobAuthorizationService, userId);
        var model = await Build(nowUtc, timeZone, visibility.Apply(TenantContext.Ticket.AsNoTracking()), openings, showsNames);

        model.Queues = (await queueService.GetCounts(mine: false)).Items;
        return model;
    }

    public async Task<WallboardModel> GetForKioskAt(DateTime nowUtc, string? timeZone = null)
    {
        var showsNames = await TenantContext.Company.AsNoTracking().Select(x => x.WallboardShowsNames).FirstOrDefaultAsync();

        // The minimum audience: no user, so no job grants; the one rule that needs no user is "not a confidential job".
        var model = await Build(nowUtc, timeZone, TenantContext.Ticket.AsNoTracking().Where(t => !t.Job!.IsConfidential), OpeningVisibility.NonConfidential(TenantContext), showsNames);

        model.Queues = await queueService.GetKioskCounts();
        return model;
    }

    /// <summary>Everything except the queue counts, for the tickets in <paramref name="visibleTickets"/>. The one body both audiences share, so the numbers cannot differ.</summary>
    private async Task<WallboardModel> Build(DateTime nowUtc, string? timeZone, IQueryable<TenantEntity.Ticket> visibleTickets, IQueryable<TenantEntity.Opening> visibleOpenings, bool showsNames)
    {
        var zone = DeskRules.ResolveZone(timeZone);
        var week = DeskRules.BuildWeeks(nowUtc, zone)[^1];
        var localToday = DeskRules.LocalToday(nowUtc, zone);
        var todayStartUtc = DeskRules.LocalMidnightUtc(localToday, zone);

        var model = new WallboardModel { GeneratedAt = nowUtc, Today = localToday, WeekStartsOn = week.StartsOn, ShowsNames = showsNames };

        var visibleIds = visibleTickets.Select(t => t.Id);

        // First entry of each ticket into each number, kept when it falls in this week.
        var entries = new Dictionary<DeskMetricConstants, List<(Guid TicketId, DateTime At)>>();
        foreach (var metric in DeskRules.Metrics)
        {
            var rows = await DeskRules.StepReached(TenantContext.TicketStageTransition.AsNoTracking(), TenantContext.PipelineStage.AsNoTracking(), metric)
                .Where(x => visibleIds.Contains(x.TicketId))
                .GroupBy(x => x.TicketId)
                .Select(g => new { TicketId = g.Key, First = g.Min(x => x.OccurredAt) })
                .Where(x => x.First >= week.StartUtc && x.First < week.EndUtc)
                .Take(RowCap)
                .ToListAsync();
            entries[metric] = rows.Select(x => (x.TicketId, x.First)).ToList();
            model.Totals.Add(new WallboardTotalModel { Metric = metric, ThisWeek = rows.Count });
        }

        var submittalsToday = entries[DeskMetricConstants.Submittals].Where(x => x.At >= todayStartUtc).ToList();
        model.SubmittalsToday = submittalsToday.Count;

        var startsNewestFirst = entries[DeskMetricConstants.Starts].OrderByDescending(x => x.At).ToList();
        var submittalsNewestFirst = submittalsToday.OrderByDescending(x => x.At).ToList();

        // Who and what each of those tickets is: only the ones we may name or count.
        var ticketIds = entries.Values.SelectMany(x => x.Select(y => y.TicketId)).Distinct().ToList();
        var tickets = ticketIds.Count == 0
            ? new Dictionary<Guid, TicketRow>()
            : (await TenantContext.Ticket.AsNoTracking()
                .Where(t => ticketIds.Contains(t.Id))
                .Select(t => new TicketRow(t.Id, t.AssignedToUserId, t.Job!.RecruiterUserId, t.Job.Title, t.Candidate!.FirstName, t.Candidate.LastName))
                .ToListAsync()).ToDictionary(x => x.Id);

        var creditedIds = tickets.Values.Select(x => WallboardRules.CreditedTo(x.AssignedToUserId, x.JobRecruiterUserId)).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var names = creditedIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await TenantContext.UserAccount.AsNoTracking().Where(x => creditedIds.Contains(x.UserId)).Select(x => new { x.UserId, x.FirstName, x.LastName }).ToListAsync())
                .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());

        model.Leaderboard = WallboardRules.Rank(BuildLeaders(entries, tickets, names), LeaderboardSize);
        model.Starts = startsNewestFirst.Take(ListSize).Select(x => ToEvent(x, tickets, names, showsNames)).Where(x => x != null).Select(x => x!).ToList();
        model.Submittals = submittalsNewestFirst.Take(ListSize).Select(x => ToEvent(x, tickets, names, showsNames)).Where(x => x != null).Select(x => x!).ToList();

        model.PlacementMap = await BuildPlacementMap(visibleTickets, visibleOpenings, localToday);

        return model;
    }

    /// <summary>The placement map (Chunk 68d) from the same rules as the Owner tab's, with no money delegate and no home states loaded: three reads (assignments, open orders, facilities). Facility names, states, points and counts only.</summary>
    private async Task<WallboardPlacementMapModel> BuildPlacementMap(IQueryable<TenantEntity.Ticket> visibleTickets, IQueryable<TenantEntity.Opening> visibleOpenings, DateOnly localToday)
    {
        var assignments = TenantContext.Assignment.AsNoTracking().Join(visibleTickets, a => a.TicketId, t => t.Id, (a, t) => a);
        var source = await PlacementMapQueries.Load(TenantContext, assignments, visibleOpenings, localToday);
        var report = PlacementMapRules.Build(source, localToday, ZipCentroids.Shared, null);

        return new WallboardPlacementMapModel
        {
            TotalHeads = report.TotalHeads,
            TotalOpenOpenings = report.TotalOpenOpenings,
            UnmappedFacilityCount = report.UnmappedFacilityCount,
            Facilities = report.Facilities
                .Select(x => new WallboardPlacementFacilityModel
                {
                    Name = x.Name,
                    State = x.State,
                    Latitude = x.Latitude,
                    Longitude = x.Longitude,
                    HeadsNow = x.HeadsNow,
                    EndingBand = x.EndingBand,
                    OpenOpenings = x.OpenOpenings,
                })
                .ToList(),
        };
    }

    private static IEnumerable<WallboardLeaderModel> BuildLeaders(
        Dictionary<DeskMetricConstants, List<(Guid TicketId, DateTime At)>> entries, Dictionary<Guid, TicketRow> tickets, Dictionary<Guid, string> names)
    {
        var rows = new Dictionary<Guid, WallboardLeaderModel>();
        foreach (var (metric, list) in entries)
        {
            foreach (var (ticketId, _) in list)
            {
                if (!tickets.TryGetValue(ticketId, out var ticket) || WallboardRules.CreditedTo(ticket.AssignedToUserId, ticket.JobRecruiterUserId) is not { } recruiterId || !names.TryGetValue(recruiterId, out var name))
                    continue;

                if (!rows.TryGetValue(recruiterId, out var row))
                    rows[recruiterId] = row = new WallboardLeaderModel { Name = name };

                switch (metric)
                {
                    case DeskMetricConstants.Submittals: row.Submittals++; break;
                    case DeskMetricConstants.Interviews: row.Interviews++; break;
                    case DeskMetricConstants.Offers: row.Offers++; break;
                    case DeskMetricConstants.Starts: row.Starts++; break;
                }
            }
        }

        return rows.Values;
    }

    private static WallboardEventModel? ToEvent((Guid TicketId, DateTime At) entry, Dictionary<Guid, TicketRow> tickets, Dictionary<Guid, string> names, bool showsNames)
    {
        if (!tickets.TryGetValue(entry.TicketId, out var ticket))
            return null;

        var credited = WallboardRules.CreditedTo(ticket.AssignedToUserId, ticket.JobRecruiterUserId);
        return new WallboardEventModel
        {
            At = entry.At,
            JobTitle = ticket.JobTitle,
            CandidateName = showsNames ? WallboardRules.ShortName(ticket.FirstName, ticket.LastName) : null,
            RecruiterName = credited != null && names.TryGetValue(credited.Value, out var name) ? name : null,
        };
    }

    private sealed record TicketRow(Guid Id, Guid? AssignedToUserId, Guid? JobRecruiterUserId, string JobTitle, string FirstName, string LastName);
}
