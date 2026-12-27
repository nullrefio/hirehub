using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Calendar.Models;
using Nullref.HireHub.Services.Core.Features.Calendar.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.Queue.Utilities;
using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Calendar.Services;

public interface ICalendarService
{
    /// <summary>The events of a window of at most 62 days (Chunk 61): booked interviews, times offered in open self-scheduling links, assignment starts and ends, credential expiries and the days candidates were sent to clients, in start order. <paramref name="from"/> and
    /// <paramref name="to"/> are days in the caller's <paramref name="timeZone"/> (an IANA id; blank means UTC), both included. <paramref name="types"/> is a comma-separated list of <see cref="CalendarEventKindConstants"/> names (blank means all). <paramref name="mine"/> keeps the caller's own tickets
    /// (assigned to them, or on a job they run) and the interviews they sit on. Only tickets the caller may see are used (job access, confidential jobs); assignments and credential expiries need ViewCandidates tenant-wide and are left out without it. Credential expiries come from the 53b radar, so they cover
    /// 90 days back to 26 weeks ahead. No rate or document is ever returned. 422 <c>invalid_range</c>, <c>range_too_large</c>, <c>invalid_types</c>.</summary>
    [QueryMethod]
    Task<CalendarModel> GetEvents(DateOnly from, DateOnly to, string? types = null, bool mine = false, string? timeZone = null);

    /// <summary>The candidates in an interview stage with nothing booked and no open slot offer (the 60b "Interviews not scheduled" rule), most urgent first, at most 200. Same visibility as <see cref="GetEvents"/>; <paramref name="mine"/> keeps the caller's own tickets.</summary>
    [QueryMethod]
    Task<UnscheduledInterviewsModel> GetUnscheduled(bool mine = false);
}

/// <summary>
/// Chunk 61 (AGENCY-WORKFLOW-PLAN.md): "what is happening this week?". One query per source, each narrowed by the board's <see cref="TicketVisibility"/> (so a confidential job's interview never reaches someone who cannot see the job), and by My Desk's "mine"
/// (<see cref="SubmittalQueries.MyTickets"/>). The Unscheduled list reuses the queue rule (<see cref="QueueQueries.InterviewsNotScheduled"/>) so the panel and the 60b queue cannot disagree.
/// </summary>
[ScopedLifetime]
public class CalendarService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    ICredentialExpiryRadarService credentialExpiryRadarService)
    : ServiceBase(serviceConfiguration), ICalendarService
{
    /// <summary>"Now" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateTime NowUtc() => DateTime.UtcNow;

    private static readonly CalendarEventKindConstants[] NeedViewCandidates =
        [CalendarEventKindConstants.AssignmentStart, CalendarEventKindConstants.AssignmentEnd, CalendarEventKindConstants.CredentialExpiry];

    public async Task<CalendarModel> GetEvents(DateOnly from, DateOnly to, string? types = null, bool mine = false, string? timeZone = null)
    {
        var window = CalendarRules.ResolveWindow(from, to, timeZone);
        var asked = CalendarRules.ParseTypes(types);
        var now = NowUtc();
        var userId = UserContextService.UserId;

        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);
        var canViewCandidates = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewCandidates);
        var kinds = asked.Where(k => canViewCandidates || !NeedViewCandidates.Contains(k)).ToList();

        var visible = visibility.Apply(TenantContext.Ticket.AsNoTracking());
        var myTickets = SubmittalQueries.MyTickets(TenantContext, visibility, userId);
        var visibleIds = visible.Select(t => t.Id);
        var mineIds = myTickets.Select(t => t.Id);
        var scopeIds = mine ? mineIds : visibleIds;

        var events = new List<CalendarEventModel>();
        var truncated = false;

        if (kinds.Contains(CalendarEventKindConstants.Interview))
            truncated |= Add(events, await Interviews(window, visibleIds, mineIds, mine, userId));
        if (kinds.Contains(CalendarEventKindConstants.SlotOffer))
            truncated |= Add(events, await SlotOffers(window, visibleIds, mineIds, mine, userId, now));
        if (kinds.Contains(CalendarEventKindConstants.AssignmentStart))
            truncated |= Add(events, await AssignmentDays(window, scopeIds, start: true));
        if (kinds.Contains(CalendarEventKindConstants.AssignmentEnd))
            truncated |= Add(events, await AssignmentDays(window, scopeIds, start: false));
        if (kinds.Contains(CalendarEventKindConstants.CredentialExpiry))
            truncated |= Add(events, await CredentialExpiries(window, mine, userId, now));
        if (kinds.Contains(CalendarEventKindConstants.Submittal))
            truncated |= Add(events, await Submittals(window, visibleIds, mineIds, mine, userId));

        return new CalendarModel { From = from, To = to, Mine = mine, Truncated = truncated, Kinds = kinds, Events = CalendarRules.Sort(events) };
    }

    public async Task<UnscheduledInterviewsModel> GetUnscheduled(bool mine = false)
    {
        var now = NowUtc();
        var userId = UserContextService.UserId;
        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);
        var tickets = mine ? SubmittalQueries.MyTickets(TenantContext, visibility, userId) : visibility.Apply(TenantContext.Ticket.AsNoTracking());

        var rows = await QueueQueries.InterviewsNotScheduled(TenantContext, tickets, now)
            .Select(t => new
            {
                t.Id,
                t.CandidateId,
                First = t.Candidate!.FirstName,
                Last = t.Candidate.LastName,
                Job = t.Job!.Title,
                StageName = t.CurrentStage!.Name,
                Kind = t.CurrentStage.Kind,
                t.CurrentStage.TargetDays,
                t.CurrentStageEnteredAt,
            })
            .Take(QueueRules.MaxEntries)
            .ToListAsync();

        var byTicket = rows.ToDictionary(x => x.Id);
        var ordered = QueueRules.Sort(rows.Select(x => new QueueEntry(
            x.Id,
            QueueRules.StageDueAt(x.Kind, x.TargetDays, x.CurrentStageEnteredAt),
            x.CurrentStageEnteredAt,
            QueueRules.InterviewDetail(x.StageName, x.CurrentStageEnteredAt, now))));

        return new UnscheduledInterviewsModel
        {
            GeneratedAt = now,
            Mine = mine,
            Total = ordered.Count,
            Items = ordered.Take(CalendarRules.MaxUnscheduled).Select(e =>
            {
                var row = byTicket[e.TicketId];
                return new UnscheduledInterviewModel
                {
                    TicketId = row.Id,
                    CandidateId = row.CandidateId,
                    CandidateName = CalendarRules.PersonName(row.First, row.Last),
                    JobTitle = row.Job,
                    StageName = row.StageName,
                    Since = row.CurrentStageEnteredAt,
                    DueAt = e.DueAt,
                    Detail = e.Detail,
                };
            }).ToList(),
        };
    }

    /// <summary>Adds one source's events, at most <see cref="CalendarRules.MaxEventsPerSource"/>; true when some were left out.</summary>
    private static bool Add(List<CalendarEventModel> into, List<CalendarEventModel> source)
    {
        into.AddRange(source.Take(CalendarRules.MaxEventsPerSource));
        return source.Count > CalendarRules.MaxEventsPerSource;
    }

    private async Task<List<CalendarEventModel>> Interviews(CalendarWindow window, IQueryable<Guid> visibleIds, IQueryable<Guid> mineIds, bool mine, Guid userId)
    {
        var rows = await TenantContext.InterviewPanel.AsNoTracking()
            .Where(p => p.Status == InterviewPanelStatusConstants.Scheduled && p.ScheduledStart >= window.StartUtc && p.ScheduledStart < window.EndUtc
                && visibleIds.Contains(p.TicketId)
                && (!mine || mineIds.Contains(p.TicketId) || p.Participants.Any(x => x.UserId == userId)))
            .OrderBy(p => p.ScheduledStart).ThenBy(p => p.Id)
            .Select(p => new
            {
                p.TicketId,
                p.ScheduledStart,
                p.ScheduledEnd,
                p.Ticket!.CandidateId,
                First = p.Ticket.Candidate!.FirstName,
                Last = p.Ticket.Candidate.LastName,
                Job = p.Ticket.Job!.Title,
            })
            .Take(CalendarRules.MaxEventsPerSource + 1)
            .ToListAsync();

        return rows.Select(x => new CalendarEventModel
        {
            Kind = CalendarEventKindConstants.Interview,
            Start = x.ScheduledStart,
            End = x.ScheduledEnd,
            Title = CalendarRules.InterviewTitle(CalendarRules.PersonName(x.First, x.Last), x.Job),
            TicketId = x.TicketId,
            CandidateId = x.CandidateId,
        }).ToList();
    }

    private async Task<List<CalendarEventModel>> SlotOffers(CalendarWindow window, IQueryable<Guid> visibleIds, IQueryable<Guid> mineIds, bool mine, Guid userId, DateTime now)
    {
        var rows = await TenantContext.InterviewSlotOption.AsNoTracking()
            .Where(o => o.Start >= window.StartUtc && o.Start < window.EndUtc
                && o.InterviewSlotOffer!.Status == InterviewSlotOfferStatusConstants.Open && o.InterviewSlotOffer.ExpiresAt > now
                && visibleIds.Contains(o.InterviewSlotOffer.TicketId)
                && (!mine || mineIds.Contains(o.InterviewSlotOffer.TicketId) || o.InterviewSlotOffer.CreatedByUserId == userId))
            .OrderBy(o => o.Start).ThenBy(o => o.Id)
            .Select(o => new
            {
                o.InterviewSlotOffer!.TicketId,
                o.Start,
                o.End,
                o.InterviewSlotOffer.Ticket!.CandidateId,
                First = o.InterviewSlotOffer.Ticket.Candidate!.FirstName,
                Last = o.InterviewSlotOffer.Ticket.Candidate.LastName,
                Job = o.InterviewSlotOffer.Ticket.Job!.Title,
            })
            .Take(CalendarRules.MaxEventsPerSource + 1)
            .ToListAsync();

        return rows.Select(x => new CalendarEventModel
        {
            Kind = CalendarEventKindConstants.SlotOffer,
            Start = x.Start,
            End = x.End,
            Title = CalendarRules.OfferedTimeTitle(CalendarRules.PersonName(x.First, x.Last), x.Job),
            TicketId = x.TicketId,
            CandidateId = x.CandidateId,
        }).ToList();
    }

    /// <summary>Starts or last days of the assignments (cancelled ones never happen, so they are left out; an assignment ended early ends on the stored last day worked).</summary>
    private async Task<List<CalendarEventModel>> AssignmentDays(CalendarWindow window, IQueryable<Guid> scopeIds, bool start)
    {
        var assignments = TenantContext.Assignment.AsNoTracking()
            .Where(a => (a.Status == null || a.Status != AssignmentStatusConstants.Cancelled) && scopeIds.Contains(a.TicketId));
        assignments = start
            ? assignments.Where(a => a.StartDate >= window.From && a.StartDate <= window.To).OrderBy(a => a.StartDate).ThenBy(a => a.Id)
            : assignments.Where(a => a.EndDate >= window.From && a.EndDate <= window.To).OrderBy(a => a.EndDate).ThenBy(a => a.Id);

        var rows = await assignments
            .Select(a => new
            {
                a.Id,
                a.TicketId,
                a.CandidateId,
                a.StartDate,
                a.EndDate,
                First = a.Candidate!.FirstName,
                Last = a.Candidate.LastName,
                a.Facility,
                Job = a.Job!.Title,
            })
            .Take(CalendarRules.MaxEventsPerSource + 1)
            .ToListAsync();

        return rows.Select(x =>
        {
            var name = CalendarRules.PersonName(x.First, x.Last);
            var place = string.IsNullOrWhiteSpace(x.Facility) ? x.Job : x.Facility.Trim();
            return new CalendarEventModel
            {
                Kind = start ? CalendarEventKindConstants.AssignmentStart : CalendarEventKindConstants.AssignmentEnd,
                Start = CalendarRules.DayStartUtc(start ? x.StartDate : x.EndDate),
                IsAllDay = true,
                Title = start ? CalendarRules.AssignmentStartTitle(name, place) : CalendarRules.AssignmentEndTitle(name, place),
                TicketId = x.TicketId,
                AssignmentId = x.Id,
                CandidateId = x.CandidateId,
            };
        }).ToList();
    }

    /// <summary>The 53b radar's credentials whose expiry day is in the window. The radar sees 90 days back and up to 182 days ahead, so a window outside that shows nothing for this kind.</summary>
    private async Task<List<CalendarEventModel>> CredentialExpiries(CalendarWindow window, bool mine, Guid userId, DateTime now)
    {
        var today = DateOnly.FromDateTime(now);
        var days = Math.Clamp(window.To.DayNumber - today.DayNumber, CredentialExpiryRadar.MinDays, CredentialExpiryRadar.MaxDays);
        var radar = await credentialExpiryRadarService.GetExpiring(today, days, mine ? userId : null);

        return radar.Items
            .Where(x => x.ExpiresOn >= window.From && x.ExpiresOn <= window.To)
            .Select(x => new CalendarEventModel
            {
                Kind = CalendarEventKindConstants.CredentialExpiry,
                Start = CalendarRules.DayStartUtc(x.ExpiresOn),
                IsAllDay = true,
                Title = CalendarRules.CredentialTitle(x.Name, x.CredentialType, x.IsExpired),
                TicketId = x.ActiveTicketId,
                CandidateId = x.CandidateId,
            })
            .ToList();
    }

    private async Task<List<CalendarEventModel>> Submittals(CalendarWindow window, IQueryable<Guid> visibleIds, IQueryable<Guid> mineIds, bool mine, Guid userId)
    {
        var rows = await TenantContext.Submittal.AsNoTracking()
            .Where(s => s.SubmittedAt >= window.StartUtc && s.SubmittedAt < window.EndUtc
                && visibleIds.Contains(s.TicketId)
                && (!mine || mineIds.Contains(s.TicketId) || s.SubmittedByUserId == userId))
            .OrderBy(s => s.SubmittedAt).ThenBy(s => s.Id)
            .Select(s => new
            {
                s.TicketId,
                s.SubmittedAt,
                s.Ticket!.CandidateId,
                First = s.Ticket.Candidate!.FirstName,
                Last = s.Ticket.Candidate.LastName,
                Job = s.Ticket.Job!.Title,
                ContactFirst = s.ClientContact != null ? s.ClientContact.FirstName : null,
                ContactLast = s.ClientContact != null ? s.ClientContact.LastName : null,
            })
            .Take(CalendarRules.MaxEventsPerSource + 1)
            .ToListAsync();

        return rows.Select(x => new CalendarEventModel
        {
            Kind = CalendarEventKindConstants.Submittal,
            Start = x.SubmittedAt,
            Title = CalendarRules.SubmittalTitle(CalendarRules.PersonName(x.First, x.Last), x.Job, x.ContactFirst == null ? null : CalendarRules.PersonName(x.ContactFirst, x.ContactLast)),
            TicketId = x.TicketId,
            CandidateId = x.CandidateId,
        }).ToList();
    }
}
