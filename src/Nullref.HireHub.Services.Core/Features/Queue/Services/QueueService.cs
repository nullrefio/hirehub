using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Features.Desk.Utilities;
using Nullref.HireHub.Services.Core.Features.Feedback.Utilities;
using Nullref.HireHub.Services.Core.Features.Queue.Models;
using Nullref.HireHub.Services.Core.Features.Queue.Utilities;
using Nullref.HireHub.Services.Core.Features.SavedView.Utilities;
using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using Nullref.HireHub.Services.Core.Filtering;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Queue.Services;

public interface IQueueService
{
    /// <summary>The live count of every fixed queue the caller may work (in display order) and of each saved view they pinned (Chunk 60b). <paramref name="mine"/> keeps only the caller's own tickets (assigned to them, or on a job they run);
    /// <paramref name="clientId"/> only tickets at that client. Credentials expiring, Ending soon and Not clear to start (Chunk 64b) are left out for a caller without ViewCandidates tenant-wide. Each count is the length of the matching list.</summary>
    [QueryMethod]
    Task<QueueCountsModel> GetCounts(bool mine = false, Guid? clientId = null);

    /// <summary>The counts the kiosk wallboard shows (Chunk 63e follow-up), for a screen with no signed-in user: every ticket except those of confidential jobs, the five queues that are not about the clinician (Credentials expiring, Ending soon and Not clear to start need ViewCandidates, which nobody has here), no pinned views. Not a query method; only <c>IWallboardService</c> calls it, for a verified kiosk request.</summary>
    Task<List<QueueCountModel>> GetKioskCounts();

    /// <summary>A page of one queue's tickets, most urgent (earliest due time) first, as pipeline-grid rows plus the reason (Chunk 60b). 404 for a queue the caller may not work (Credentials expiring and Ending soon without ViewCandidates tenant-wide).
    /// Visibility is the board's: only tickets the caller may see (job access, confidential jobs).</summary>
    [QueryMethod]
    Task<PaginatedResponseModel<QueueItemModel>> List(QueueKindConstants kind, QueueListQueryModel query);

    /// <summary>A page of the tickets of a saved view the caller pinned as a custom queue, in the same order and shape. 404 for a view that is not theirs, is not pinned or no longer exists.</summary>
    [QueryMethod]
    Task<PaginatedResponseModel<QueueItemModel>> ListSavedView(Guid savedViewId, QueueListQueryModel query);
}

/// <summary>
/// Chunk 60b (AGENCY-WORKFLOW-PLAN.md): "what needs me, most urgent first?". Every queue is one fixed rule (see <see cref="QueueRules"/>) that resolves to a list of <see cref="QueueEntry"/> in due-time order; the counts are the lengths of those lists and a page is a slice of the
/// same list, so a count can never differ from its list. The rules reuse the queries of the chunks they come from: the 58b no-reply predicate (<see cref="SubmittalQueries"/>), the 60a stage clock (<see cref="SlaClock"/>), the 53b credential radar, the 54c ending-soon predicate
/// as My Desk applies it, and the 50a feedback timing. Rows are the pipeline grid's (<see cref="ITicketGridService.RowsForTickets"/>). Visibility is the board's <see cref="TicketVisibility"/> and "mine" is My Desk's (<see cref="SubmittalQueries.MyTickets"/>). No rate is read.
/// </summary>
[ScopedLifetime]
public class QueueService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    ITicketFilterEvaluator filterEvaluator,
    ITicketGridService ticketGridService,
    ICredentialExpiryRadarService credentialExpiryRadarService)
    : ServiceBase(serviceConfiguration), IQueueService
{
    /// <summary>The fixed queues in the order the rail shows them.</summary>
    public static readonly QueueKindConstants[] Order =
    [
        QueueKindConstants.NotContacted,
        QueueKindConstants.AwaitingClient,
        QueueKindConstants.PastTarget,
        QueueKindConstants.InterviewsNotScheduled,
        QueueKindConstants.FeedbackOwed,
        QueueKindConstants.CredentialsExpiring,
        QueueKindConstants.EndingSoon,
        QueueKindConstants.ClearToStart,
    ];

    /// <summary>"Now" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateTime NowUtc() => DateTime.UtcNow;

    public async Task<QueueCountsModel> GetCounts(bool mine = false, Guid? clientId = null)
    {
        var now = NowUtc();
        var context = await OpenScope(mine, clientId);

        var model = new QueueCountsModel { GeneratedAt = now, Mine = mine };
        foreach (var kind in Order)
        {
            if (!context.CanWork(kind))
                continue;
            model.Items.Add(new QueueCountModel { Kind = kind, Count = (await Resolve(kind, context, now)).Count });
        }

        var pinned = await TenantContext.SavedView.AsNoTracking()
            .Where(x => x.OwnerUserId == context.UserId && x.QueuePinned && x.Subject == SavedViewSubjectConstants.TicketBoard)
            .OrderBy(x => x.Name).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.Name })
            .ToListAsync();
        foreach (var view in pinned)
            model.Pinned.Add(new PinnedQueueCountModel { SavedViewId = view.Id, Name = view.Name, Count = (await ResolveSavedView(view.Id, context, now)).Count });

        return model;
    }

    public async Task<List<QueueCountModel>> GetKioskCounts()
    {
        var now = NowUtc();
        var context = new QueueScope(Guid.Empty, TenantContext.Ticket.AsNoTracking().Where(t => !t.Job!.IsConfidential), CanViewCandidates: false);

        var counts = new List<QueueCountModel>();
        foreach (var kind in Order)
        {
            if (!context.CanWork(kind))
                continue;
            counts.Add(new QueueCountModel { Kind = kind, Count = (await Resolve(kind, context, now)).Count });
        }

        return counts;
    }

    public async Task<PaginatedResponseModel<QueueItemModel>> List(QueueKindConstants kind, QueueListQueryModel query)
    {
        query.Validate();
        var now = NowUtc();
        var context = await OpenScope(query.Mine == true, query.ClientId);
        if (!Enum.IsDefined(kind) || !context.CanWork(kind))
            throw new KeyNotFoundException($"{nameof(List)}: queue {kind} not found.");

        return await Page(await Resolve(kind, context, now), query, now);
    }

    public async Task<PaginatedResponseModel<QueueItemModel>> ListSavedView(Guid savedViewId, QueueListQueryModel query)
    {
        query.Validate();
        var now = NowUtc();
        var context = await OpenScope(query.Mine == true, query.ClientId);
        var pinned = await TenantContext.SavedView.AsNoTracking()
            .AnyAsync(x => x.Id == savedViewId && x.OwnerUserId == context.UserId && x.QueuePinned && x.Subject == SavedViewSubjectConstants.TicketBoard);
        if (!pinned)
            throw new KeyNotFoundException($"{nameof(ListSavedView)}: pinned queue {savedViewId} not found.");

        return await Page(await ResolveSavedView(savedViewId, context, now), query, now);
    }

    private async Task<PaginatedResponseModel<QueueItemModel>> Page(List<QueueEntry> entries, QueueListQueryModel query, DateTime now)
    {
        var pageSize = query.PageSize < 1 ? 25 : Math.Min(query.PageSize, QueueRules.MaxPageSize);
        var pageNumber = Math.Max(query.PageNumber, 1);
        var page = entries.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList();

        var rows = (await ticketGridService.RowsForTickets(page.Select(x => x.TicketId).ToList(), now)).ToDictionary(x => x.TicketId);
        var items = new List<QueueItemModel>(page.Count);
        foreach (var entry in page)
        {
            if (!rows.TryGetValue(entry.TicketId, out var row))
                continue;
            items.Add(new QueueItemModel { Row = row, DueAt = entry.DueAt, DueState = SlaClock.StateOrNull(entry.DueAt, now), Detail = entry.Detail });
        }

        return new PaginatedResponseModel<QueueItemModel>
        {
            Items = items,
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalItems = entries.Count,
        };
    }

    /// <summary>The caller, what they may see and the ticket set every rule starts from: what the board shows them (job access, confidential jobs), narrowed to their own tickets for "mine" and to a client's for a client scope.</summary>
    private async Task<QueueScope> OpenScope(bool mine, Guid? clientId)
    {
        var userId = UserContextService.UserId;
        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);
        var tickets = mine ? SubmittalQueries.MyTickets(TenantContext, visibility, userId) : visibility.Apply(TenantContext.Ticket.AsNoTracking());
        tickets = await SavedViewTicketFilter.ApplyScope(filterEvaluator, TenantContext, tickets, clientId, null);
        var canViewCandidates = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewCandidates);
        return new QueueScope(userId, tickets, canViewCandidates);
    }

    private Task<List<QueueEntry>> Resolve(QueueKindConstants kind, QueueScope scope, DateTime now) => kind switch
    {
        QueueKindConstants.NotContacted => NotContacted(scope, now),
        QueueKindConstants.AwaitingClient => AwaitingClient(scope, now),
        QueueKindConstants.PastTarget => PastTarget(scope, now),
        QueueKindConstants.InterviewsNotScheduled => InterviewsNotScheduled(scope, now),
        QueueKindConstants.FeedbackOwed => FeedbackOwed(scope, now),
        QueueKindConstants.CredentialsExpiring => CredentialsExpiring(scope, now),
        QueueKindConstants.EndingSoon => EndingSoon(scope, now),
        QueueKindConstants.ClearToStart => ClearToStart(scope, now),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private async Task<List<QueueEntry>> NotContacted(QueueScope scope, DateTime now)
    {
        var cutoff = QueueRules.NotContactedCutoff(now);
        var rows = await scope.Tickets
            .Where(t => t.CurrentStage!.Kind == StageKindConstants.Active && t.CreatedTimestamp < cutoff
                && !TenantContext.TicketEmail.Any(e => e.TicketId == t.Id)
                && !TenantContext.Message.Any(m => !m.IsDeleted && m.Conversation!.TicketId == t.Id && m.SenderParty!.StaffUserId != null)
                && !TenantContext.TicketStageTransition.Any(x => x.TicketId == t.Id && x.FromStageId != null && x.ActorUserId != null && !x.IsAutomated))
            .Select(t => new { t.Id, t.CreatedTimestamp })
            .Take(QueueRules.MaxEntries)
            .ToListAsync();

        return QueueRules.Sort(rows.Select(x => new QueueEntry(x.Id, QueueRules.NotContactedDueAt(x.CreatedTimestamp), x.CreatedTimestamp, QueueRules.NotContactedDetail(x.CreatedTimestamp, now))));
    }

    private async Task<List<QueueEntry>> AwaitingClient(QueueScope scope, DateTime now)
    {
        var feedbackHours = await SubmittalQueries.FeedbackHours(TenantContext);
        var ids = scope.Tickets.Select(t => t.Id);
        var rows = await SubmittalQueries.NoReply(TenantContext.Submittal.AsNoTracking(), now, feedbackHours)
            .Where(s => ids.Contains(s.TicketId))
            .Select(s => new
            {
                s.TicketId,
                s.SubmittedAt,
                s.Status,
                ContactFirst = s.ClientContact != null ? s.ClientContact.FirstName : null,
                ContactLast = s.ClientContact != null ? s.ClientContact.LastName : null,
            })
            .Take(QueueRules.MaxEntries)
            .ToListAsync();

        return QueueRules.Sort(QueueRules.OnePerTicket(rows.Select(x => new QueueEntry(
            x.TicketId,
            SlaClock.SubmittalDueAt(x.Status, x.SubmittedAt, feedbackHours),
            x.SubmittedAt,
            QueueRules.AwaitingClientDetail(x.ContactFirst == null ? null : $"{x.ContactFirst} {x.ContactLast}", x.SubmittedAt, now)))));
    }

    private async Task<List<QueueEntry>> PastTarget(QueueScope scope, DateTime now)
    {
        var rows = await scope.Tickets
            .Where(t => t.CurrentStage!.Kind == StageKindConstants.Active && t.CurrentStage.TargetDays > 0)
            .Select(t => new { t.Id, t.CurrentStageEnteredAt, Kind = t.CurrentStage!.Kind, t.CurrentStage.TargetDays, StageName = t.CurrentStage.Name })
            .ToListAsync();

        var entries = new List<QueueEntry>();
        foreach (var row in rows)
        {
            if (QueueRules.StageDueAt(row.Kind, row.TargetDays, row.CurrentStageEnteredAt) is not { } due || SlaClock.State(due, now) != BoardDueStateConstants.Late)
                continue;
            entries.Add(new QueueEntry(row.Id, due, row.CurrentStageEnteredAt, QueueRules.PastTargetDetail(row.StageName, row.TargetDays ?? 0, due, now)));
        }

        return QueueRules.Sort(entries.Take(QueueRules.MaxEntries));
    }

    private async Task<List<QueueEntry>> InterviewsNotScheduled(QueueScope scope, DateTime now)
    {
        var rows = await QueueQueries.InterviewsNotScheduled(TenantContext, scope.Tickets, now)
            .Select(t => new { t.Id, t.CurrentStageEnteredAt, Kind = t.CurrentStage!.Kind, t.CurrentStage.TargetDays, StageName = t.CurrentStage.Name })
            .Take(QueueRules.MaxEntries)
            .ToListAsync();

        return QueueRules.Sort(rows.Select(x => new QueueEntry(
            x.Id,
            QueueRules.StageDueAt(x.Kind, x.TargetDays, x.CurrentStageEnteredAt),
            x.CurrentStageEnteredAt,
            QueueRules.InterviewDetail(x.StageName, x.CurrentStageEnteredAt, now))));
    }

    private async Task<List<QueueEntry>> FeedbackOwed(QueueScope scope, DateTime now)
    {
        var configured = await TenantContext.Company.AsNoTracking().Select(x => (int?)x.FeedbackReminderAfterHours).Take(1).ToListAsync();
        var feedbackHours = QueueRules.FeedbackHours(configured.Count == 0 ? null : configured[0]);
        var cutoff = QueueRules.FeedbackOwedCutoff(now, feedbackHours);

        var ids = scope.Tickets.Select(t => t.Id);
        var submitted = TenantContext.ScorecardSubmission.AsNoTracking().Where(s => s.Status == ScorecardSubmissionStatusConstants.Submitted);
        var rows = await TenantContext.InterviewPanel.AsNoTracking()
            .Where(p => p.Status == InterviewPanelStatusConstants.Scheduled && p.ScheduledEnd <= cutoff
                && ids.Contains(p.TicketId)
                && (p.Ticket!.CurrentStage!.Kind == StageKindConstants.Active || p.Ticket.CurrentStage.Kind == StageKindConstants.OnHold)
                && TenantContext.InterviewKit.Any(k => k.InterviewPanelId == p.Id)
                && p.Participants.Any(x => !submitted.Any(s => s.InterviewerUserId == x.UserId && s.InterviewKit!.InterviewPanelId == p.Id)))
            .Select(p => new
            {
                p.TicketId,
                p.ScheduledEnd,
                Missing = p.Participants.Count(x => !submitted.Any(s => s.InterviewerUserId == x.UserId && s.InterviewKit!.InterviewPanelId == p.Id)),
            })
            .Take(QueueRules.MaxEntries)
            .ToListAsync();

        return QueueRules.Sort(QueueRules.OnePerTicket(rows.Select(x => new QueueEntry(
            x.TicketId,
            FeedbackReminderDue(x.ScheduledEnd, feedbackHours),
            x.ScheduledEnd,
            QueueRules.FeedbackDetail(x.Missing, x.ScheduledEnd, now)))));
    }

    private static DateTime FeedbackReminderDue(DateTime scheduledEnd, int feedbackHours) => FeedbackReminderRules.FirstDueAt(scheduledEnd, feedbackHours);

    private async Task<List<QueueEntry>> CredentialsExpiring(QueueScope scope, DateTime now)
    {
        var today = DateOnly.FromDateTime(now);
        var radar = await credentialExpiryRadarService.GetExpiring(today, DeskRules.CredentialDays);
        var mine = radar.Items.Where(x => x.ActiveTicketId != null && (x.IsExpired || x.DaysUntilExpiry <= DeskRules.CredentialDays)).ToList();
        if (mine.Count == 0)
            return [];

        // The radar applied the caller's job visibility; the scope narrows it to "mine" / a client and drops tickets outside it.
        var wanted = mine.Select(x => x.ActiveTicketId!.Value).Distinct().ToList();
        var inScope = (await scope.Tickets.Where(t => wanted.Contains(t.Id)).Select(t => t.Id).ToListAsync()).ToHashSet();

        var entries = new List<QueueEntry>();
        foreach (var group in mine.Where(x => inScope.Contains(x.ActiveTicketId!.Value)).GroupBy(x => x.ActiveTicketId!.Value))
        {
            var first = group.OrderBy(x => x.ExpiresOn).ThenBy(x => x.CredentialType, StringComparer.Ordinal).First();
            var due = QueueRules.DayStartUtc(first.ExpiresOn);
            entries.Add(new QueueEntry(group.Key, due, due, QueueRules.CredentialDetail(first.CredentialType, first.DaysUntilExpiry, group.Count() - 1)));
        }

        return QueueRules.Sort(entries);
    }

    private async Task<List<QueueEntry>> EndingSoon(QueueScope scope, DateTime now)
    {
        var today = DateOnly.FromDateTime(now);
        var windowEnd = today.AddDays(DeskRules.EndingSoonDays);
        var ids = scope.Tickets.Select(t => t.Id);
        var rows = await TenantContext.Assignment.AsNoTracking()
            .Where(a => a.Status == null && a.StartDate <= today && a.EndDate >= today && a.EndDate <= windowEnd
                && !TenantContext.AssignmentRedeployOutcome.Any(o => o.AssignmentId == a.Id)
                && ids.Contains(a.TicketId))
            .Select(a => new { a.TicketId, a.EndDate })
            .Take(QueueRules.MaxEntries)
            .ToListAsync();

        return QueueRules.Sort(QueueRules.OnePerTicket(rows.Select(x =>
        {
            var due = QueueRules.DayStartUtc(x.EndDate);
            return new QueueEntry(x.TicketId, due, due, QueueRules.EndingDetail(x.EndDate.DayNumber - today.DayNumber));
        })));
    }

    /// <summary>Chunk 64b: scheduled starts in the next 14 days whose required credentials are not all ready (the same <see cref="ClearToStartQueries"/> as the endpoint), due on the start date. No money is read.</summary>
    private async Task<List<QueueEntry>> ClearToStart(QueueScope scope, DateTime now)
    {
        var today = DateOnly.FromDateTime(now);
        var items = await ClearToStartQueries.Load(TenantContext, scope.Tickets, today, ClearToStartRules.DefaultDays, includeMoney: false);
        return QueueRules.Sort(QueueRules.OnePerTicket(items.Take(QueueRules.MaxEntries).Select(x =>
        {
            var due = QueueRules.DayStartUtc(x.StartDate);
            return new QueueEntry(x.TicketId, due, due, ClearToStartRules.Detail(x.DaysToStart, x.Missing));
        })));
    }

    /// <summary>A pinned saved view: the tickets the view's filter selects among the scope's (and not hidden as old closed cards, like the board), by their stage clock.</summary>
    private async Task<List<QueueEntry>> ResolveSavedView(Guid savedViewId, QueueScope scope, DateTime now)
    {
        var tickets = TicketVisibility.ApplyAutoHide(scope.Tickets, await TicketVisibility.LoadHideClosedAfterDays(TenantContext), now);
        tickets = await SavedViewTicketFilter.Apply(filterEvaluator, TenantContext, scope.UserId, tickets, savedViewId);
        var rows = await tickets
            .Select(t => new { t.Id, t.CurrentStageEnteredAt, Kind = t.CurrentStage!.Kind, t.CurrentStage.TargetDays, StageName = t.CurrentStage.Name })
            .Take(QueueRules.MaxEntries)
            .ToListAsync();

        return QueueRules.Sort(rows.Select(x => new QueueEntry(
            x.Id,
            QueueRules.StageDueAt(x.Kind, x.TargetDays, x.CurrentStageEnteredAt),
            x.CurrentStageEnteredAt,
            QueueRules.SavedViewDetail(x.StageName, x.CurrentStageEnteredAt, now))));
    }

    private sealed record QueueScope(Guid UserId, IQueryable<TenantEntity.Ticket> Tickets, bool CanViewCandidates)
    {
        /// <summary>The wallet and contract queues are about the clinician, so they need ViewCandidates tenant-wide (the radar's and My Desk's rule).</summary>
        public bool CanWork(QueueKindConstants kind) => kind is not (QueueKindConstants.CredentialsExpiring or QueueKindConstants.EndingSoon or QueueKindConstants.ClearToStart) || CanViewCandidates;
    }
}
