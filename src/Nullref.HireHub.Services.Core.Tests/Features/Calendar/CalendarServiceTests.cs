using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Calendar.Models;
using Nullref.HireHub.Services.Core.Features.Calendar.Services;
using Nullref.HireHub.Services.Core.Features.Calendar.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Calendar;

/// <summary>
/// Chunk 61: the Calendar's window limit, each of its six sources, the type filter, "mine", time zones, visibility (confidential jobs, ViewCandidates) and the Unscheduled list. The clock is the board-signals one (Wednesday 2026-09-30 12:00 UTC).
/// </summary>
public class CalendarServiceTests : CredentialReadinessTestBase
{
    private static readonly DateOnly WeekFrom = new(2026, 9, 28);
    private static readonly DateOnly WeekTo = new(2026, 10, 4);

    private sealed class FixedClockCalendarService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService, ICredentialExpiryRadarService radar)
        : CalendarService(serviceConfiguration, jobAuthorizationService, radar)
    {
        protected override DateTime NowUtc() => Now;
    }

    private CalendarService Calendar()
    {
        var jobs = GetJobAuthorizationService();
        return GetService<FixedClockCalendarService>(jobs, GetService<CredentialExpiryRadarService>(jobs));
    }

    private async Task<CalendarModel> Events(DateOnly? from = null, DateOnly? to = null, string? types = null, bool mine = false, string? zone = null)
        => await Calendar().GetEvents(from ?? WeekFrom, to ?? WeekTo, types, mine, zone);

    private Guid SeedOptions(Guid ticketId, DateTime expiresAt, InterviewSlotOfferStatusConstants status, params DateTime[] starts)
    {
        using var context = OpenTenantContext();
        var offer = new TenantEntity.InterviewSlotOffer { TicketId = ticketId, Token = Guid.NewGuid().ToString("N"), Status = status, ExpiresAt = expiresAt, CreatedByUserId = Guid.NewGuid() };
        context.InterviewSlotOffer.Add(offer);
        foreach (var start in starts)
            context.InterviewSlotOption.Add(new TenantEntity.InterviewSlotOption { InterviewSlotOfferId = offer.Id, Start = start, End = start.AddHours(1) });
        context.SaveChanges();
        return offer.Id;
    }

    private void Submit(Guid ticketId, DateTime at, Guid? by = null, string? contactFirst = null, string? contactLast = null)
    {
        using var context = OpenTenantContext();
        Guid? contactId = null;
        if (contactFirst != null)
        {
            var (clientId, _) = SeedClientWithFacility("Mercy Health", "Mercy North");
            var contact = new TenantEntity.ClientContact { ClientId = clientId, FirstName = contactFirst, LastName = contactLast ?? "Contact" };
            context.ClientContact.Add(contact);
            context.SaveChanges();
            contactId = contact.Id;
        }

        context.Submittal.Add(new TenantEntity.Submittal { TicketId = ticketId, SubmittedAt = at, SubmittedByUserId = by ?? Guid.NewGuid(), ClientContactId = contactId });
        context.SaveChanges();
    }

    private static DateTime Utc(int month, int day, int hour = 0) => new(2026, month, day, hour, 0, 0, DateTimeKind.Utc);

    // ---------- range limit and types ----------

    [Fact]
    public async Task TheRange_IsAtMost62Days_BothEndsIncluded()
    {
        SeedWorld();
        SignInAsAdmin();

        var ok = await Events(WeekFrom, WeekFrom.AddDays(61));
        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Events(WeekFrom, WeekFrom.AddDays(62)));

        Assert.Equal(WeekFrom, ok.From);
        Assert.Equal(WeekFrom.AddDays(61), ok.To);
        Assert.Equal("range_too_large", ex.Code);
        Assert.Equal("range_too_large", (await Assert.ThrowsAsync<CodedUnprocessableException>(() => Events(WeekFrom, WeekFrom.AddYears(2)))).Code);
    }

    [Fact]
    public async Task TheRange_CannotBeReversed_AndASingleDayIsFine()
    {
        SeedWorld();
        SignInAsAdmin();

        Assert.Equal("invalid_range", (await Assert.ThrowsAsync<CodedUnprocessableException>(() => Events(WeekTo, WeekFrom))).Code);
        Assert.Empty((await Events(WeekFrom, WeekFrom)).Events);
    }

    [Fact]
    public void ParseTypes_BlankIsEveryKind_NamesAndNumbersAreAccepted_AnUnknownOneIsRefused()
    {
        Assert.Equal(CalendarRules.AllKinds, CalendarRules.ParseTypes(null));
        Assert.Equal(CalendarRules.AllKinds, CalendarRules.ParseTypes("  "));
        Assert.Equal([CalendarEventKindConstants.Interview, CalendarEventKindConstants.Submittal], CalendarRules.ParseTypes("submittal, INTERVIEW,interview,5"));
        Assert.Equal("invalid_types", Assert.Throws<CodedUnprocessableException>(() => CalendarRules.ParseTypes("Interview,Party")).Code);
        Assert.Equal("invalid_types", Assert.Throws<CodedUnprocessableException>(() => CalendarRules.ParseTypes("99")).Code);
    }

    // ---------- sources ----------

    [Fact]
    public async Task Interviews_AreScheduledPanelsStartingInTheRange_WithCandidateJobAndEnd()
    {
        var world = SeedWorld();
        var me = SignInAsAdmin();
        var ticket = SeedTicket(world);
        SeedPanel(ticket, Utc(9, 30, 14), [me]);
        SeedPanel(ticket, Utc(9, 27, 14), [me]);                                           // the day before the range
        SeedPanel(ticket, Utc(10, 5, 0), [me]);                                            // the day after
        SeedPanel(ticket, Utc(10, 1, 9), [me], status: InterviewPanelStatusConstants.Cancelled);

        var model = await Events();

        var item = Assert.Single(model.Events);
        Assert.Equal(CalendarEventKindConstants.Interview, item.Kind);
        Assert.Equal(Utc(9, 30, 14), item.Start);
        Assert.Equal(Utc(9, 30, 15), item.End);
        Assert.False(item.IsAllDay);
        Assert.Equal("Interview: Ada Lovelace, Staff Nurse", item.Title);
        Assert.Equal(ticket, item.TicketId);
        Assert.Equal(world.CandidateId, item.CandidateId);
        Assert.Null(item.AssignmentId);
    }

    [Fact]
    public async Task OfferedTimes_AreTheOptionsOfOpenUnexpiredOffers_OneEventPerOption()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        var ticket = SeedTicket(world);
        SeedOptions(ticket, Now.AddDays(3), InterviewSlotOfferStatusConstants.Open, Utc(10, 1, 10), Utc(10, 2, 10), Utc(10, 9, 10));
        SeedOptions(ticket, Now.AddHours(-1), InterviewSlotOfferStatusConstants.Open, Utc(10, 1, 11));          // expired
        SeedOptions(ticket, Now.AddDays(3), InterviewSlotOfferStatusConstants.Fulfilled, Utc(10, 1, 12));
        SeedOptions(ticket, Now.AddDays(3), InterviewSlotOfferStatusConstants.Cancelled, Utc(10, 1, 13));

        var model = await Events();

        Assert.Equal([Utc(10, 1, 10), Utc(10, 2, 10)], model.Events.Select(x => x.Start));
        Assert.All(model.Events, x =>
        {
            Assert.Equal(CalendarEventKindConstants.SlotOffer, x.Kind);
            Assert.Equal("Times offered to Ada Lovelace, Staff Nurse", x.Title);
            Assert.Equal(x.Start.AddHours(1), x.End);
            Assert.Equal(ticket, x.TicketId);
        });
    }

    [Fact]
    public async Task Assignments_ShowTheirFirstAndLastDayAsAllDayEvents_CancelledOnesNever()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        var starting = SeedTicket(world, world.HiredStageId);
        var startId = SeedAssignment(starting, new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 24));
        var ending = SeedTicket(world, world.HiredStageId);
        var endId = SeedAssignment(ending, new DateOnly(2026, 7, 6), new DateOnly(2026, 10, 2));
        var shortStay = SeedTicket(world, world.HiredStageId);
        var shortId = SeedAssignment(shortStay, new DateOnly(2026, 9, 29), new DateOnly(2026, 9, 30));
        var early = SeedTicket(world, world.HiredStageId);
        var earlyId = SeedAssignment(early, new DateOnly(2026, 7, 6), new DateOnly(2026, 10, 3), AssignmentStatusConstants.EndedEarly);
        SeedAssignment(SeedTicket(world, world.HiredStageId), new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 3), AssignmentStatusConstants.Cancelled);
        SeedAssignment(SeedTicket(world, world.HiredStageId), new DateOnly(2026, 8, 1), new DateOnly(2026, 9, 27));          // ended before the range

        var model = await Events();

        Assert.All(model.Events, x => Assert.True(x.IsAllDay));
        Assert.Equal(
            [(CalendarEventKindConstants.AssignmentStart, shortId, Utc(9, 29)), (CalendarEventKindConstants.AssignmentEnd, shortId, Utc(9, 30)), (CalendarEventKindConstants.AssignmentStart, startId, Utc(10, 1)),
                (CalendarEventKindConstants.AssignmentEnd, endId, Utc(10, 2)), (CalendarEventKindConstants.AssignmentEnd, earlyId, Utc(10, 3))],
            model.Events.Select(x => (x.Kind, x.AssignmentId!.Value, x.Start)));
        Assert.Equal("Starts: Ada Lovelace at Staff Nurse", model.Events.First(x => x.AssignmentId == startId).Title);
        Assert.Equal("Ends: Ada Lovelace at Staff Nurse", model.Events.First(x => x.AssignmentId == endId).Title);
        Assert.Equal(starting, model.Events.First(x => x.AssignmentId == startId).TicketId);
        Assert.Equal(world.CandidateId, model.Events.First(x => x.AssignmentId == startId).CandidateId);
    }

    [Fact]
    public async Task AnAssignmentsFacilityNamesThePlace_WhenItHasOne()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        var ticket = SeedTicket(world, world.HiredStageId);
        var id = SeedAssignment(ticket, new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 24));
        using (var context = OpenTenantContext())
        {
            context.Assignment.Single(x => x.Id == id).Facility = "Mercy North";
            context.SaveChanges();
        }

        Assert.Equal("Starts: Ada Lovelace at Mercy North", Assert.Single((await Events()).Events).Title);
    }

    [Fact]
    public async Task CredentialExpiries_AreTheRadarsItemsWhoseExpiryDayIsInTheRange()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        var type = SeedType("RN licence");
        var ready = SeedReadyTicket(world, "soon@example.com", "Soon job");
        Give("soon@example.com", type, expiresOn: Today.AddDays(2));                        // Friday 2 October
        var past = SeedReadyTicket(world, "gone@example.com", "Gone job");
        Give("gone@example.com", type, expiresOn: Today.AddDays(-1));                       // yesterday: expired
        SeedReadyTicket(world, "later@example.com", "Later job");
        Give("later@example.com", type, expiresOn: Today.AddDays(40));
        SeedReadyTicket(world, "bad@example.com", "Rejected job");
        Give("bad@example.com", type, CandidateCredentialStatusConstants.Rejected, Today.AddDays(1));

        var model = await Events();

        Assert.Equal(2, model.Events.Count);
        var expired = model.Events[0];
        Assert.Equal(CalendarEventKindConstants.CredentialExpiry, expired.Kind);
        Assert.Equal(Utc(9, 29), expired.Start);
        Assert.True(expired.IsAllDay);
        Assert.StartsWith("RN licence expired: ", expired.Title);
        Assert.Equal(past.TicketId, expired.TicketId);
        Assert.Equal(past.CandidateId, expired.CandidateId);
        Assert.Equal(Utc(10, 2), model.Events[1].Start);
        Assert.StartsWith("RN licence expires: ", model.Events[1].Title);
        Assert.Equal(ready.TicketId, model.Events[1].TicketId);

        var later = await Events(Today.AddDays(38), Today.AddDays(42));
        Assert.Single(later.Events);
    }

    [Fact]
    public async Task Submittals_ShowTheDayACandidateWasSentToAClient_WithTheContactWhenThereIsOne()
    {
        var world = SeedWorld();
        var me = SignInAsAdmin();
        var ticket = SeedTicket(world);
        Submit(ticket, Utc(9, 29, 15), me);
        Submit(ticket, Utc(10, 1, 9), me, "Grace", "Hopper");
        Submit(ticket, Utc(10, 5, 9), me);                                                  // after the range
        Submit(ticket, Utc(9, 27, 9), me);

        var model = await Events();

        Assert.Equal([Utc(9, 29, 15), Utc(10, 1, 9)], model.Events.Select(x => x.Start));
        Assert.All(model.Events, x => Assert.Equal(CalendarEventKindConstants.Submittal, x.Kind));
        Assert.Equal("Sent to client: Ada Lovelace, Staff Nurse", model.Events[0].Title);
        Assert.Equal("Sent to Grace Hopper: Ada Lovelace, Staff Nurse", model.Events[1].Title);
        Assert.Null(model.Events[0].End);
        Assert.False(model.Events[0].IsAllDay);
    }

    [Fact]
    public async Task Events_AreInStartOrder_AcrossSources_AndKindsListsEverySourceForAnAdmin()
    {
        var world = SeedWorld();
        var me = SignInAsAdmin();
        var ticket = SeedTicket(world);
        SeedPanel(ticket, Utc(10, 1, 14), [me]);
        Submit(ticket, Utc(10, 1, 9), me);
        SeedAssignment(SeedTicket(world, world.HiredStageId), new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 24));

        var model = await Events();

        Assert.Equal([CalendarEventKindConstants.AssignmentStart, CalendarEventKindConstants.Submittal, CalendarEventKindConstants.Interview], model.Events.Select(x => x.Kind));
        Assert.Equal(CalendarRules.AllKinds, model.Kinds);
        Assert.False(model.Truncated);
        Assert.False(model.Mine);
    }

    [Fact]
    public async Task Types_NarrowTheAnswer_AndKindsReportsWhatWasAsked()
    {
        var world = SeedWorld();
        var me = SignInAsAdmin();
        var ticket = SeedTicket(world);
        SeedPanel(ticket, Utc(10, 1, 14), [me]);
        Submit(ticket, Utc(10, 1, 9), me);

        var model = await Events(types: "Submittal");

        var item = Assert.Single(model.Events);
        Assert.Equal(CalendarEventKindConstants.Submittal, item.Kind);
        Assert.Equal([CalendarEventKindConstants.Submittal], model.Kinds);
    }

    // ---------- time zones ----------

    [Fact]
    public async Task TimedEvents_AreSelectedByTheCallersLocalDays_AllDayEventsByTheirDate()
    {
        var world = SeedWorld();
        var me = SignInAsAdmin();
        var ticket = SeedTicket(world);
        SeedPanel(ticket, Utc(10, 1, 3), [me]);                                             // 22:00 on 30 September in Chicago (UTC-5)
        SeedPanel(ticket, Utc(10, 1, 6), [me]);                                             // 01:00 on 1 October in Chicago
        SeedAssignment(SeedTicket(world, world.HiredStageId), new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 24));

        var october = await Events(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 1), zone: "America/Chicago");
        var utc = await Events(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 1));
        var september = await Events(new DateOnly(2026, 9, 30), new DateOnly(2026, 9, 30), zone: "America/Chicago");

        Assert.Equal([CalendarEventKindConstants.AssignmentStart, CalendarEventKindConstants.Interview], october.Events.Select(x => x.Kind).Distinct());
        Assert.Single(october.Events, x => x.Kind == CalendarEventKindConstants.Interview);
        Assert.Equal(Utc(10, 1, 6), october.Events.Single(x => x.Kind == CalendarEventKindConstants.Interview).Start);
        Assert.Equal(2, utc.Events.Count(x => x.Kind == CalendarEventKindConstants.Interview));
        Assert.Equal(Utc(10, 1, 3), Assert.Single(september.Events).Start);
    }

    [Fact]
    public async Task AnUnknownTimeZone_MeansUtc()
    {
        var world = SeedWorld();
        var me = SignInAsAdmin();
        SeedPanel(SeedTicket(world), Utc(10, 1, 3), [me]);

        Assert.Single((await Events(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 1), zone: "Mars/Olympus")).Events);
    }

    // ---------- mine ----------

    [Fact]
    public async Task Mine_KeepsMyTickets_AndTheInterviewsISitOn_ForEverySource()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates);
        var other = SeedUser("Olga");
        var otherJob = SeedJob(world, title: "Someone else's");
        var assigned = SeedTicket(world, jobId: otherJob);
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == assigned).AssignedToUserId = me;
            context.SaveChanges();
        }

        var theirs = SeedTicket(world, jobId: otherJob);
        var sitting = SeedTicket(world, jobId: otherJob);

        SeedPanel(assigned, Utc(10, 1, 9), [other]);
        SeedPanel(theirs, Utc(10, 1, 10), [other]);
        SeedPanel(sitting, Utc(10, 1, 11), [me]);
        SeedOptions(assigned, Now.AddDays(3), InterviewSlotOfferStatusConstants.Open, Utc(10, 2, 9));
        SeedOptions(theirs, Now.AddDays(3), InterviewSlotOfferStatusConstants.Open, Utc(10, 2, 10));
        Submit(assigned, Utc(10, 1, 12), other);
        Submit(theirs, Utc(10, 1, 13), other);
        Submit(theirs, Utc(10, 1, 14), me);                                                 // I sent it
        var hired = SeedTicket(world, world.HiredStageId, jobId: otherJob);
        SeedAssignment(hired, new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 24));
        var mineHired = SeedTicket(world, world.HiredStageId, jobId: otherJob);
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == mineHired).AssignedToUserId = me;
            context.SaveChanges();
        }

        SeedAssignment(mineHired, new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 24));

        var everyone = await Events();
        var mine = await Events(mine: true);

        Assert.Equal(10, everyone.Events.Count);
        Assert.True(mine.Mine);
        Assert.Equal(
            ExpectedMine(assigned, sitting, theirs, mineHired),
            mine.Events.Select(x => (x.Kind, x.TicketId!.Value)).OrderBy(x => x.Kind).ThenBy(x => x.Item2).ToList());
    }

    private static List<(CalendarEventKindConstants, Guid)> ExpectedMine(Guid assigned, Guid sitting, Guid theirs, Guid mineHired)
        => new List<(CalendarEventKindConstants, Guid)>
        {
            (CalendarEventKindConstants.Interview, assigned), (CalendarEventKindConstants.Interview, sitting), (CalendarEventKindConstants.SlotOffer, assigned), (CalendarEventKindConstants.AssignmentStart, mineHired),
            (CalendarEventKindConstants.Submittal, assigned), (CalendarEventKindConstants.Submittal, theirs),
        }.OrderBy(x => x.Item1).ThenBy(x => x.Item2).ToList();

    [Fact]
    public async Task Mine_ForCredentialExpiries_UsesTheRadarsRecruiterFilter()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates);
        var type = SeedType("BLS");
        var mineTicket = SeedReadyTicket(world, "mine@example.com", "My job");
        Give("mine@example.com", type, expiresOn: Today.AddDays(2));
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == mineTicket.TicketId).AssignedToUserId = me;
            context.SaveChanges();
        }

        SeedReadyTicket(world, "theirs@example.com", "Their job");
        Give("theirs@example.com", type, expiresOn: Today.AddDays(2));

        Assert.Equal(2, (await Events()).Events.Count);
        Assert.Equal(mineTicket.TicketId, Assert.Single((await Events(mine: true)).Events).TicketId);
    }

    // ---------- visibility ----------

    [Fact]
    public async Task Visibility_AConfidentialJobsEventsAreLeftOutForSomeoneWhoCannotSeeIt_InEverySource()
    {
        var world = SeedWorld();
        var admin = SignInAsAdmin();
        var secret = SeedJob(world, confidential: true, title: "Secret");
        var type = SeedType("RN licence");
        var open = SeedTicket(world);
        var hiddenTicket = SeedTicket(world, jobId: secret);
        SeedPanel(open, Utc(10, 1, 9), [admin]);
        SeedPanel(hiddenTicket, Utc(10, 1, 10), [admin]);
        SeedOptions(open, Now.AddDays(3), InterviewSlotOfferStatusConstants.Open, Utc(10, 2, 9));
        SeedOptions(hiddenTicket, Now.AddDays(3), InterviewSlotOfferStatusConstants.Open, Utc(10, 2, 10));
        Submit(open, Utc(10, 1, 12), admin);
        Submit(hiddenTicket, Utc(10, 1, 13), admin);
        SeedAssignment(SeedTicket(world, world.HiredStageId), new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 24));
        SeedAssignment(SeedTicket(world, world.HiredStageId, jobId: secret), new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 24));
        var hiddenCandidate = SeedCandidate("Cora", "Vance");
        SetEmail(hiddenCandidate, "cora@example.com");
        SeedTicket(world, jobId: secret, candidateId: hiddenCandidate);
        Give("cora@example.com", type, expiresOn: Today.AddDays(2));

        var asAdmin = await Events();
        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates);
        var asViewer = await Events();

        Assert.Equal(9, asAdmin.Events.Count);
        Assert.Equal(5, asViewer.Events.Count);
        Assert.DoesNotContain(asViewer.Events, x => x.TicketId == hiddenTicket || x.Title.Contains("Secret"));
        Assert.Equal(
            [CalendarEventKindConstants.Interview, CalendarEventKindConstants.SlotOffer, CalendarEventKindConstants.AssignmentStart, CalendarEventKindConstants.CredentialExpiry, CalendarEventKindConstants.Submittal],
            asViewer.Events.Select(x => x.Kind).Distinct().OrderBy(x => x).ToList());
        // The credential radar names the clinician (ViewCandidates) but never the confidential job: the event carries no ticket.
        Assert.Null(asViewer.Events.Single(x => x.Kind == CalendarEventKindConstants.CredentialExpiry).TicketId);
    }

    [Fact]
    public async Task Visibility_AssignmentsAndCredentialExpiriesNeedViewCandidates_AndTheKindsSayWhichSourcesAreShown()
    {
        var world = SeedWorld();
        var admin = SignInAsAdmin();
        var type = SeedType("RN licence");
        SeedReadyTicket(world, "soon@example.com", "Soon job");
        Give("soon@example.com", type, expiresOn: Today.AddDays(2));
        SeedAssignment(SeedTicket(world, world.HiredStageId), new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 24));
        SeedPanel(SeedTicket(world), Utc(10, 1, 9), [admin]);

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var boardOnly = await Events();
        var askedForHidden = await Events(types: "AssignmentStart,CredentialExpiry");
        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates);
        var withCandidates = await Events();

        Assert.Equal([CalendarEventKindConstants.Interview], boardOnly.Events.Select(x => x.Kind));
        Assert.Equal([CalendarEventKindConstants.Interview, CalendarEventKindConstants.SlotOffer, CalendarEventKindConstants.Submittal], boardOnly.Kinds);
        Assert.Empty(askedForHidden.Events);
        Assert.Empty(askedForHidden.Kinds);
        Assert.Equal(3, withCandidates.Events.Count);
        Assert.Equal(CalendarRules.AllKinds, withCandidates.Kinds);
    }

    // ---------- unscheduled ----------

    private Guid AddStage(World world, string name, StageMilestoneConstants milestone, int? target = null)
    {
        using var context = OpenTenantContext();
        var stage = new TenantEntity.PipelineStage { PipelineId = world.PipelineId, Name = name, Ordinal = 50 + context.PipelineStage.Count(), Kind = StageKindConstants.Active, Milestone = milestone, TargetDays = target };
        context.PipelineStage.Add(stage);
        context.SaveChanges();
        return stage.Id;
    }

    [Fact]
    public async Task Unscheduled_IsThe60bInterviewsNotScheduledRule_MostUrgentFirst()
    {
        var world = SeedWorld();
        var me = SignInAsAdmin();
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview, target: 3);
        var onsite = AddStage(world, "Onsite", StageMilestoneConstants.Onsite);
        var screen = AddStage(world, "Screen", StageMilestoneConstants.Screen);

        var late = SeedTicket(world, interview, daysInStage: 5);
        var noTarget = SeedTicket(world, onsite, daysInStage: 8, candidateId: SeedCandidate("Grace", "Hopper"));
        var pastPanel = SeedTicket(world, interview, daysInStage: 1);
        SeedPanel(pastPanel, Now.AddDays(-2), [me]);
        var booked = SeedTicket(world, interview, daysInStage: 2);
        SeedPanel(booked, Now.AddHours(2), [me]);
        var offered = SeedTicket(world, interview, daysInStage: 2);
        SeedOptions(offered, Now.AddDays(3), InterviewSlotOfferStatusConstants.Open, Utc(10, 2, 9));
        SeedTicket(world, screen, daysInStage: 2);

        var model = await Calendar().GetUnscheduled();

        Assert.Equal([late, pastPanel, noTarget], model.Items.Select(x => x.TicketId));
        Assert.Equal(3, model.Total);
        Assert.Equal(Now, model.GeneratedAt);
        var first = model.Items[0];
        Assert.Equal("Ada Lovelace", first.CandidateName);
        Assert.Equal("Staff Nurse", first.JobTitle);
        Assert.Equal("Interview", first.StageName);
        Assert.Equal(world.CandidateId, first.CandidateId);
        Assert.Equal(Now.AddDays(-5), first.Since);
        Assert.Equal(Now.AddDays(-5).AddDays(3), first.DueAt);
        Assert.Equal("Nothing booked; in Interview for 5d", first.Detail);
        Assert.Null(model.Items[2].DueAt);
        Assert.Equal("Grace Hopper", model.Items[2].CandidateName);
    }

    [Fact]
    public async Task Unscheduled_ListsAtMost200_AndTotalIsTheWholeLength()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview);
        using (var context = OpenTenantContext())
        {
            for (var i = 0; i < CalendarRules.MaxUnscheduled + 5; i++)
                context.Ticket.Add(new TenantEntity.Ticket
                {
                    PortalToken = Guid.NewGuid().ToString("N"), Title = "card", CandidateId = world.CandidateId, JobId = world.JobId, CurrentStageId = interview, CurrentStageEnteredAt = Now.AddHours(-i),
                });
            context.SaveChanges();
        }

        var model = await Calendar().GetUnscheduled();

        Assert.Equal(CalendarRules.MaxUnscheduled, model.Items.Count);
        Assert.Equal(CalendarRules.MaxUnscheduled + 5, model.Total);
    }

    [Fact]
    public async Task Unscheduled_FollowsVisibilityAndMine()
    {
        var world = SeedWorld();
        var secret = SeedJob(world, confidential: true, title: "Secret");
        var otherJob = SeedJob(world, title: "Someone else's");
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview);
        var open = SeedTicket(world, interview, daysInStage: 1);
        var hidden = SeedTicket(world, interview, jobId: secret, daysInStage: 1);
        var assigned = SeedTicket(world, interview, jobId: otherJob, daysInStage: 2);

        var me = SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == assigned).AssignedToUserId = me;
            context.SaveChanges();
        }

        var visible = await Calendar().GetUnscheduled();
        var mine = await Calendar().GetUnscheduled(mine: true);

        Assert.Equal([assigned, open], visible.Items.Select(x => x.TicketId));
        Assert.DoesNotContain(visible.Items, x => x.TicketId == hidden);
        Assert.Equal([assigned], mine.Items.Select(x => x.TicketId));
        Assert.True(mine.Mine);

        SignInAsAdmin();
        Assert.Equal(3, (await Calendar().GetUnscheduled()).Total);
    }
}
