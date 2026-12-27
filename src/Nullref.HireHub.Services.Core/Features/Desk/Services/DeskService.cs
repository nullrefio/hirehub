using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Features.Desk.Models;
using Nullref.HireHub.Services.Core.Features.Desk.Utilities;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Utilities;
using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Desk.Services;

public interface IDeskService
{
    /// <summary>The signed-in user's My Desk (Chunk 55a): four weekly numbers with 12-week series, the Expiring credentials tile and the to-do list. <paramref name="timeZone"/> is the caller's IANA time zone
    /// (the browser's), used only to decide where the Monday-to-Sunday weeks start; unknown or missing means UTC. No permission beyond being signed in: the numbers and the to-do list are the caller's own, and the
    /// credentials tile and ending-soon lines are filled only for a caller who holds ViewCandidates tenant-wide.</summary>
    [QueryMethod]
    Task<DeskModel> GetMine(string? timeZone = null);

    /// <summary>The same with the clock passed in, so the week edges are testable.</summary>
    Task<DeskModel> GetMineAt(DateTime nowUtc, string? timeZone = null);
}

/// <summary>
/// Chunk 55a (PLACEMENT-INSIGHTS-PLAN.md): the web twin of the mobile <c>recruiter/today</c> feed. It does not repeat that feed's queries; it composes them:
/// <list type="bullet">
/// <item>The to-do lines for stalled candidates, scorecards owed and unread messages come from <see cref="IRecruiterTodayService.GetDeskSectionsAt"/>, the same code (and so the same rules and the same "my jobs")
/// the mobile Today uses, so the two never disagree about what is stalled.</item>
/// <item>The Expiring credentials tile comes from <see cref="ICredentialExpiryRadarService"/> (53b), narrowed to the caller's own candidates; the ending-soon lines use the 54c queue's predicate (an Active assignment whose last
/// day is today through +28 days, on a ticket the caller may see) without the job matching, which the desk does not show. A clinician with an outcome already logged in the queue is not listed again: someone has followed up.</item>
/// <item>The four weekly numbers are counted here from <c>TicketStageTransition</c> (see <see cref="DeskRules"/> for the milestone mapping and the first-entry rule), on the caller's tickets: tickets assigned to them, and tickets
/// on jobs where they are the recruiter or hold the Recruiter or Coordinator job role. Visibility is <see cref="TicketVisibility"/>, so a confidential job is counted only for someone who may see it.</item>
/// </list>
/// A fixed number of queries whatever the data: one per number (four), plus the ones above. No rate, percentage, name of anyone but the candidate, or demographic field is ever returned.
/// </summary>
[ScopedLifetime]
public class DeskService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    IUserAccountService userAccountService,
    IRecruiterTodayService recruiterTodayService,
    ICredentialExpiryRadarService credentialExpiryRadarService)
    : ServiceBase(serviceConfiguration), IDeskService
{
    /// <summary>The most lines of one to-do group (the totals are exact).</summary>
    public const int ItemCap = RecruiterTodayService.SectionCap;

    public Task<DeskModel> GetMine(string? timeZone = null) => GetMineAt(DateTime.UtcNow, timeZone);

    public async Task<DeskModel> GetMineAt(DateTime nowUtc, string? timeZone = null)
    {
        var userId = UserContextService.UserId;
        var zone = DeskRules.ResolveZone(timeZone);
        var weeks = DeskRules.BuildWeeks(nowUtc, zone);
        var localToday = DeskRules.LocalToday(nowUtc, zone);
        var utcToday = DateOnly.FromDateTime(nowUtc);

        var permissions = await userAccountService.GetEffectivePermissions(userId);
        var canReadCandidates = permissions.Contains(PermissionConstants.ViewCandidates);

        var model = new DeskModel
        {
            GeneratedAt = nowUtc,
            Today = localToday,
            WeekStartsOn = weeks[^1].StartsOn,
        };

        // The to-do lines shared with the mobile feed (also tells whether this is a hiring manager).
        var shared = await recruiterTodayService.GetDeskSectionsAt(nowUtc);
        model.IsHiringManagerMode = shared.IsHiringManagerMode;

        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);
        var myTickets = MyTickets(visibility, userId);

        model.Metrics = await BuildMetrics(myTickets, weeks, nowUtc);

        // Chunk 62b: the weekly targets in force today. No rows at all (the usual state) leaves every tile exactly as before.
        var canSeeRates = permissions.Contains(PermissionConstants.ViewRates);
        var targets = await RecruiterTargetQueries.Load(TenantContext, localToday, canSeeRates, [userId]);
        foreach (var metric in model.Metrics)
        {
            if (targets.Resolve(userId, RecruiterTargetRules.FromDeskMetric(metric.Metric), localToday) is { } target)
            {
                metric.Target = target.PerWeek;
                metric.TargetIsPersonal = target.IsPersonal;
            }
        }

        if (canReadCandidates)
        {
            model.Credentials = await BuildCredentials(userId, utcToday);
            model.ClearToStart = await BuildClearToStart(myTickets, utcToday, permissions.Contains(PermissionConstants.ViewRates));
        }

        if (canSeeRates)
        {
            var spread = await BuildSpread(visibility, myTickets, weeks[^1].StartsOn, localToday, permissions.Contains(PermissionConstants.ViewAnalytics));
            if (targets.Resolve(userId, RecruiterTargetMetricConstants.Spread, localToday) is { } spreadTarget)
            {
                spread.Target = spreadTarget.PerWeek;
                spread.TargetIsPersonal = spreadTarget.IsPersonal;
            }

            model.Spread = spread;
            model.BookedGp = await BuildBookedGp(visibility, myTickets, utcToday, permissions.Contains(PermissionConstants.ViewAnalytics));
        }

        if (!shared.IsHiringManagerMode)
            model.Todo.Add(new DeskTodoGroupModel { Kind = DeskTodoKindConstants.Stalled, Total = shared.StalledTotal, Items = shared.Stalled.Select(ToStalledItem).ToList() });

        model.Todo.Add(new DeskTodoGroupModel { Kind = DeskTodoKindConstants.ScorecardOwed, Total = shared.ScorecardsOwedTotal, Items = shared.ScorecardsOwed.Select(ToScorecardItem).ToList() });

        if (!shared.IsHiringManagerMode)
            model.Todo.Add(new DeskTodoGroupModel { Kind = DeskTodoKindConstants.UnreadMessage, Total = shared.UnreadMessagesConversations, Items = shared.UnreadMessages.Select(ToUnreadItem).ToList() });

        if (canReadCandidates)
        {
            model.Todo.Add(await BuildEndingSoon(myTickets, utcToday));
            model.Todo.Add(await BuildAwaitingClient(myTickets, nowUtc));
        }

        model.TodoTotal = model.Todo.Sum(x => x.Total);
        return model;
    }

    /// <summary>The tickets that are the caller's and that they may see: assigned to them, or on a job they run (recruiter, or a Recruiter or Coordinator job role).</summary>
    private IQueryable<TenantEntity.Ticket> MyTickets(TicketVisibility visibility, Guid userId) => SubmittalQueries.MyTickets(TenantContext, visibility, userId);

    /// <summary>One query per number: the first moment each of the caller's tickets reached the point, kept when it falls inside the twelve weeks. "First" is taken over all history (a candidate who reached
    /// Interview months ago and came back is not new this week), which is why the lower bound is applied after the grouping.</summary>
    private async Task<List<DeskMetricModel>> BuildMetrics(IQueryable<TenantEntity.Ticket> myTickets, IReadOnlyList<DeskWeek> weeks, DateTime nowUtc)
    {
        var myTicketIds = myTickets.Select(t => t.Id);
        var windowStart = weeks[0].StartUtc;
        var result = new List<DeskMetricModel>(DeskRules.Metrics.Length);

        foreach (var metric in DeskRules.Metrics)
        {
            var firstEntries = await DeskRules.StepReached(TenantContext.TicketStageTransition.AsNoTracking(), TenantContext.PipelineStage.AsNoTracking(), metric)
                .Where(x => myTicketIds.Contains(x.TicketId))
                .GroupBy(x => x.TicketId)
                .Select(g => g.Min(x => x.OccurredAt))
                .Where(first => first >= windowStart)
                .ToListAsync();

            result.Add(DeskRules.BuildMetric(metric, firstEntries, weeks, nowUtc));
        }

        return result;
    }

    /// <summary>Chunk 62a: the Weekly spread tile for the current local week. One query for the caller's assignments and, with ViewAnalytics, one for the whole agency's (visibility as everywhere on the desk). Only called for a caller with ViewRates.</summary>
    private async Task<DeskSpreadModel> BuildSpread(TicketVisibility visibility, IQueryable<TenantEntity.Ticket> myTickets, DateOnly weekStart, DateOnly today, bool includeTeam)
    {
        var weekEnd = weekStart.AddDays(6);
        var (spread, count, thin, without) = Summarise(await SpreadQueries.Load(TenantContext, myTickets, weekStart, weekEnd), weekStart, weekEnd, today);
        var model = new DeskSpreadModel
        {
            WeekStartsOn = weekStart,
            WeekEndsOn = weekEnd,
            MySpread = spread,
            MyAssignmentCount = count,
            MyThinCount = thin,
            MyAssignmentsWithoutRates = without,
            ThinBelow = SpreadRules.ThinBelow,
        };

        if (includeTeam)
        {
            var team = Summarise(await SpreadQueries.Load(TenantContext, visibility.Apply(TenantContext.Ticket.AsNoTracking()), weekStart, weekEnd), weekStart, weekEnd, today);
            if (team.Count >= AnalyticsSuppressionHelper.MinimumSampleSize)
            {
                model.TeamSpread = team.Spread;
                model.TeamAssignmentCount = team.Count;
                model.TeamThinCount = team.Thin;
            }
        }

        return model;
    }

    /// <summary>Chunk 64a: the GP booked tile. The caller's own figures are shown whatever N (like the spread tile); the team figures need ViewAnalytics and the minimum sample of assignments with rates. Only called for a caller with ViewRates.</summary>
    private async Task<DeskBookedGpModel> BuildBookedGp(TicketVisibility visibility, IQueryable<TenantEntity.Ticket> myTickets, DateOnly today, bool includeTeam)
    {
        var weeks = BookedGpRules.DefaultWeeks;
        var horizonEnd = BookedGpRules.Horizon(today, weeks)[^1].End;
        var mineData = await BookedGpQueries.Load(TenantContext, myTickets, today, horizonEnd);
        var mine = BookedGpRules.Build(mineData.Sources, today, weeks, null, 0, 0, false, applySmallN: false);
        var model = new DeskBookedGpModel
        {
            Weeks = weeks,
            MyContracted = mine.TotalContracted ?? 0,
            MyUpside = mine.TotalUpside ?? 0,
            MyAssignmentCount = mine.AssignmentCount,
            MyEndingCount = mine.EndingCount,
        };

        if (includeTeam)
        {
            var teamData = await BookedGpQueries.Load(TenantContext, visibility.Apply(TenantContext.Ticket.AsNoTracking()), today, horizonEnd);
            var team = BookedGpRules.Build(teamData.Sources, today, weeks, BookedGpRules.ExtensionRate(teamData.Ended, teamData.Extended), teamData.Ended, teamData.Extended, false);
            if (!team.IsSuppressed)
            {
                model.TeamContracted = team.TotalContracted;
                model.TeamUpside = team.TotalUpside;
                model.TeamExpected = team.TotalExpected;
                model.ExtensionRate = team.ExtensionRate;
            }
        }

        return model;
    }

    private static (decimal Spread, int Count, int Thin, int Without) Summarise(List<SpreadSource> sources, DateOnly from, DateOnly to, DateOnly today)
    {
        decimal total = 0;
        int count = 0, thin = 0, without = 0;
        foreach (var source in sources)
        {
            var (spread, days) = SpreadRules.SpreadIn(source.Assignment, from, to);
            if (days == 0)
            {
                without++;
                continue;
            }

            total += spread;
            count++;
            if (SpreadRules.BandAround(source.Assignment, today) == MarginBandConstants.Thin)
                thin++;
        }

        return (Math.Round(total, 2, MidpointRounding.AwayFromZero), count, thin, without);
    }

    /// <summary>The tile counts, from the radar (53b) narrowed to the caller's own candidates (the radar applies job visibility itself). The radar needs ViewCandidates, which the caller has.</summary>
    private async Task<DeskCredentialsModel> BuildCredentials(Guid userId, DateOnly utcToday)
    {
        var radar = await credentialExpiryRadarService.GetExpiring(utcToday, DeskRules.CredentialDays, userId);
        return new DeskCredentialsModel
        {
            ExpiringSoon = radar.Items.Count(x => !x.IsExpired && x.DaysUntilExpiry <= DeskRules.CredentialDays),
            AlreadyExpired = radar.Items.Count(x => x.IsExpired),
            Days = DeskRules.CredentialDays,
        };
    }

    /// <summary>Chunk 64b: the caller's own scheduled starts in the next 14 days that are not clear (<see cref="ClearToStartQueries"/>, the queue's and the endpoint's rule). The GP only with ViewRates.</summary>
    private async Task<DeskClearToStartModel> BuildClearToStart(IQueryable<TenantEntity.Ticket> myTickets, DateOnly utcToday, bool includeMoney)
    {
        var items = await ClearToStartQueries.Load(TenantContext, myTickets, utcToday, ClearToStartRules.DefaultDays, includeMoney);
        return new DeskClearToStartModel
        {
            Days = ClearToStartRules.DefaultDays,
            MyCount = items.Count,
            MyGpAtRisk = includeMoney && items.Any(x => x.GpOverAssignment != null) ? items.Sum(x => x.GpOverAssignment ?? 0m) : null,
        };
    }

    /// <summary>Active assignments of the caller's tickets that end within <see cref="DeskRules.EndingSoonDays"/> days and have no redeployment outcome logged yet, soonest first.</summary>
    private async Task<DeskTodoGroupModel> BuildEndingSoon(IQueryable<TenantEntity.Ticket> myTickets, DateOnly today)
    {
        var windowEnd = today.AddDays(DeskRules.EndingSoonDays);
        var ending = TenantContext.Assignment.AsNoTracking()
            .Where(a => a.Status == null && a.StartDate <= today && a.EndDate >= today && a.EndDate <= windowEnd
                && !TenantContext.AssignmentRedeployOutcome.Any(o => o.AssignmentId == a.Id))
            .Join(myTickets, a => a.TicketId, t => t.Id, (a, t) => new EndingRow
            {
                AssignmentId = a.Id,
                TicketId = a.TicketId,
                CandidateId = a.CandidateId,
                JobId = a.JobId,
                JobTitle = t.Job!.Title,
                CandidateName = t.Candidate!.FirstName + " " + t.Candidate.LastName,
                EndDate = a.EndDate,
            });

        var total = await ending.CountAsync();
        var rows = total == 0
            ? []
            : await ending.OrderBy(x => x.EndDate).ThenBy(x => x.AssignmentId).Take(ItemCap).ToListAsync();

        return new DeskTodoGroupModel
        {
            Kind = DeskTodoKindConstants.EndingSoon,
            Total = total,
            Items = rows.Select(x => new DeskTodoItemModel
            {
                Title = x.CandidateName.Trim(),
                TicketId = x.TicketId,
                CandidateId = x.CandidateId,
                JobId = x.JobId,
                JobTitle = x.JobTitle,
                AssignmentId = x.AssignmentId,
                EndsOn = x.EndDate,
                Days = RedeploymentRules.DaysLeft(x.EndDate, today),
            }).ToList(),
        };
    }

    /// <summary>Chunk 58b: the caller's submittals the client has not answered within the company's feedback window (<c>Company.SubmittalFeedbackHours</c>, 48 hours by default), longest wait first. Waiting submittals that are still
    /// inside the window are not a to-do yet. Same tickets as the other groups, so a confidential job the caller cannot see is never listed. No rate is read.</summary>
    private async Task<DeskTodoGroupModel> BuildAwaitingClient(IQueryable<TenantEntity.Ticket> myTickets, DateTime nowUtc)
    {
        var feedbackHours = await SubmittalQueries.FeedbackHours(TenantContext);
        var myTicketIds = myTickets.Select(t => t.Id);
        var late = SubmittalQueries.NoReply(TenantContext.Submittal.AsNoTracking(), nowUtc, feedbackHours)
            .Where(s => myTicketIds.Contains(s.TicketId));

        var total = await late.CountAsync();
        var rows = total == 0
            ? []
            : await late.OrderBy(s => s.SubmittedAt).ThenBy(s => s.Id).Take(ItemCap)
                .Select(s => new AwaitingRow
                {
                    TicketId = s.TicketId,
                    CandidateId = s.Ticket!.CandidateId,
                    JobId = s.Ticket.JobId,
                    JobTitle = s.Ticket.Job!.Title,
                    CandidateName = s.Ticket.Candidate!.FirstName + " " + s.Ticket.Candidate.LastName,
                    ContactName = s.ClientContact != null ? s.ClientContact.FirstName + " " + s.ClientContact.LastName : null,
                    SubmittedAt = s.SubmittedAt,
                })
                .ToListAsync();

        return new DeskTodoGroupModel
        {
            Kind = DeskTodoKindConstants.AwaitingClient,
            Total = total,
            Items = rows.Select(x => new DeskTodoItemModel
            {
                Title = x.CandidateName.Trim(),
                TicketId = x.TicketId,
                CandidateId = x.CandidateId,
                JobId = x.JobId,
                JobTitle = x.JobTitle,
                ContactName = x.ContactName?.Trim(),
                At = x.SubmittedAt,
                Days = SubmittalRules.DaysWaiting(x.SubmittedAt, nowUtc),
            }).ToList(),
        };
    }

    private static DeskTodoItemModel ToStalledItem(RecruiterTicketCardModel card) => new()
    {
        Title = card.CandidateName.Trim(),
        TicketId = card.TicketId,
        CandidateId = card.CandidateId,
        JobId = card.JobId,
        JobTitle = card.JobTitle,
        StageName = card.StageName,
        Days = card.DaysInStage,
        TargetDays = card.TargetDays,
    };

    private static DeskTodoItemModel ToScorecardItem(TodayScorecardDueModel due) => new()
    {
        Title = due.CandidateName.Trim(),
        TicketId = due.TicketId,
        CandidateId = due.CandidateId,
        JobId = due.JobId,
        JobTitle = due.JobTitle,
        InterviewPanelId = due.InterviewPanelId,
        At = due.InterviewEndedAt,
    };

    private static DeskTodoItemModel ToUnreadItem(TodayUnreadConversationModel unread) => new()
    {
        Title = unread.Subject,
        TicketId = unread.TicketId,
        ConversationId = unread.ConversationId,
        Count = unread.UnreadCount,
        At = unread.LastMessageAt,
    };

    private sealed class AwaitingRow
    {
        public Guid TicketId { get; init; }
        public Guid CandidateId { get; init; }
        public Guid JobId { get; init; }
        public string JobTitle { get; init; } = string.Empty;
        public string CandidateName { get; init; } = string.Empty;
        public string? ContactName { get; init; }
        public DateTime SubmittedAt { get; init; }
    }

    private sealed class EndingRow
    {
        public Guid AssignmentId { get; init; }
        public Guid TicketId { get; init; }
        public Guid CandidateId { get; init; }
        public Guid JobId { get; init; }
        public string JobTitle { get; init; } = string.Empty;
        public string CandidateName { get; init; } = string.Empty;
        public DateOnly EndDate { get; init; }
    }
}
