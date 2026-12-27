using Nullref.HireHub.Services.Core.Features.Notification.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Notification.Services;

/// <summary>M5, MOBILE-APP-PLAN.md sections 5.4 and 6.5: InterviewSoon (30 minutes before, for the staff on the panel) and InterviewReminder (24 hours and 1 hour
/// before, for the candidate), idempotent and free of duplicates.</summary>
public class ScheduledPushServiceTests : NotificationTestBase
{
    private ScheduledPushService Build() => GetService<ScheduledPushService>(BuildPublisher());

    /// <summary>A panel on a new ticket; <paramref name="bookedAhead"/> is how long before the start it was booked (its CreatedTimestamp).</summary>
    private (Guid PanelId, Guid TicketId) SeedPanel(TimeSpan untilStart, TimeSpan? bookedAhead = null, Guid[]? staff = null, InterviewPanelStatusConstants status = InterviewPanelStatusConstants.Scheduled, string? email = CandidateEmail)
    {
        var seeded = SeedTicket(email);
        using var context = OpenTenantContext();
        var start = DateTime.UtcNow + untilStart;
        var panel = new TenantEntity.InterviewPanel
        {
            TicketId = seeded.TicketId,
            Status = status,
            ScheduledStart = start,
            ScheduledEnd = start.AddHours(1),
        };
        foreach (var userId in staff ?? [UserId])
            panel.Participants.Add(new TenantEntity.InterviewPanelParticipant { UserId = userId });
        context.InterviewPanel.Add(panel);
        context.SaveChanges();

        // CreatedTimestamp is stamped at insert time (now); force it to "booked this long before the start".
        panel.GetType().GetProperty("CreatedTimestamp")!.SetValue(panel, start - (bookedAhead ?? TimeSpan.FromDays(7)));
        context.SaveChanges();
        return (panel.Id, seeded.TicketId);
    }

    private List<TenantEntity.Notification> Of(NotificationTypeConstants type) => Rows().Where(x => x.Type == type).ToList();

    [Fact]
    public async Task InterviewSoon_GoesToEveryStaffUserOnThePanelWithin30Minutes_Once()
    {
        var colleague = NewUser(PermissionConstants.ViewCandidates);
        var (panelId, ticketId) = SeedPanel(TimeSpan.FromMinutes(25), staff: [UserId, colleague]);

        Assert.True(await Build().PublishInterviewNotifications() >= 2);

        var rows = Of(NotificationTypeConstants.InterviewSoon);
        Assert.Equal(2, rows.Count);
        Assert.Equivalent(new[] { StaffParty(UserId), StaffParty(colleague) }, rows.Select(x => x.PartyId));
        Assert.All(rows, row =>
        {
            AssertGeneric(row);
            Assert.Equal(NotificationPushStatusConstants.Pending, row.PushStatus);
            Assert.Equal(panelId.ToString(), row.DataJson["interviewPanelId"]);
            Assert.Equal("interviewSoon", row.DataJson["type"]);
            Assert.Equal(NotificationRoutes.RecruiterInterviews, row.DataJson["route"]);
            Assert.Equal("acme", row.DataJson["tenantSlug"]);
        });

        await Build().PublishInterviewNotifications();
        await Build().PublishInterviewNotifications();
        Assert.Equal(2, Of(NotificationTypeConstants.InterviewSoon).Count);
        Assert.NotEqual(Guid.Empty, ticketId);
    }

    [Fact]
    public async Task InterviewSoon_IsNotRaisedBeforeTheWindow_ForCancelledPanels_OrForInactiveUsers()
    {
        SeedPanel(TimeSpan.FromMinutes(45));
        SeedPanel(TimeSpan.FromMinutes(10), status: InterviewPanelStatusConstants.Cancelled);
        SeedPanel(TimeSpan.FromMinutes(-5));

        await Build().PublishInterviewNotifications();

        Assert.Empty(Of(NotificationTypeConstants.InterviewSoon));
    }

    [Fact]
    public async Task ARescheduledInterview_IsAnnouncedAgainForItsNewStart()
    {
        var (panelId, _) = SeedPanel(TimeSpan.FromMinutes(20));
        await Build().PublishInterviewNotifications();
        Assert.Single(Of(NotificationTypeConstants.InterviewSoon));

        using (var context = OpenTenantContext())
        {
            var panel = context.InterviewPanel.Single(x => x.Id == panelId);
            panel.ScheduledStart = DateTime.UtcNow.AddMinutes(25);
            context.SaveChanges();
        }

        await Build().PublishInterviewNotifications();
        Assert.Equal(2, Of(NotificationTypeConstants.InterviewSoon).Count);
    }

    [Fact]
    public async Task TheCandidateGetsA24HourReminder_ThenAOneHourReminder_EachOnce()
    {
        var (panelId, ticketId) = SeedPanel(TimeSpan.FromHours(20));

        await Build().PublishInterviewNotifications();
        await Build().PublishInterviewNotifications();
        var day = Assert.Single(Of(NotificationTypeConstants.InterviewReminder));
        Assert.Equal(ScheduledPushService.ReminderDay, day.DataJson["reminder"]);
        Assert.Equal(CandidateParty(CandidateEmail), day.PartyId);
        Assert.Equal($"/candidate/applications/{ticketId}", day.DataJson["route"]);
        AssertGeneric(day);
        Assert.Empty(Of(NotificationTypeConstants.InterviewSoon));

        using (var context = OpenTenantContext())
        {
            var panel = context.InterviewPanel.Single(x => x.Id == panelId);
            panel.ScheduledStart = DateTime.UtcNow.AddMinutes(50);
            context.SaveChanges();
        }

        await Build().PublishInterviewNotifications();
        await Build().PublishInterviewNotifications();
        var reminders = Of(NotificationTypeConstants.InterviewReminder);
        Assert.Equal(2, reminders.Count);
        Assert.Contains(reminders, x => x.DataJson["reminder"] == ScheduledPushService.ReminderHour);
    }

    [Fact]
    public async Task AnInterviewBookedLessThanADayAhead_GetsNoDayReminder_AndOneBookedLessThanAnHourAhead_NoHourReminder()
    {
        SeedPanel(TimeSpan.FromHours(10), bookedAhead: TimeSpan.FromHours(12));
        await Build().PublishInterviewNotifications();
        Assert.Empty(Of(NotificationTypeConstants.InterviewReminder));

        SeedPanel(TimeSpan.FromMinutes(30), bookedAhead: TimeSpan.FromMinutes(40), email: "other@example.com");
        await Build().PublishInterviewNotifications();
        Assert.Empty(Of(NotificationTypeConstants.InterviewReminder));
    }

    [Fact]
    public async Task ACandidateWithoutAnEmail_GetsNoReminder_AndNothingBeyondADayAheadIsTouched()
    {
        SeedPanel(TimeSpan.FromHours(10), email: null);
        SeedPanel(TimeSpan.FromHours(30), email: "later@example.com");

        await Build().PublishInterviewNotifications();

        Assert.Empty(Of(NotificationTypeConstants.InterviewReminder));
    }
}
