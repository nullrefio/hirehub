using Nullref.HireHub.Services.Core.Features.Desk.Models;
using Nullref.HireHub.Services.Core.Features.Queue.Models;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Models;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.ScheduledDigest;

/// <summary>Chunk 63d: the pure half of the weekly digest: the schedule check, the week slot (time zones, daylight saving, the catch-up window, once per slot) and the wording of the e-mail and the chat post.</summary>
public class ScheduledDigestRulesTests
{
    private static DateTime Utc(int month, int day, int hour = 0, int minute = 0) => new(2026, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static readonly TimeZoneInfo Chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    // ---------- the schedule check ----------

    private static List<string> Problems(int day = 1, int hour = 8, string? zone = "UTC", DigestChannelConstants channel = DigestChannelConstants.Email, Guid? chat = null, params DigestSectionConstants[] sections)
        => ScheduledDigestRules.CheckSchedule(day, hour, zone, channel, chat, sections.Length == 0 ? [DigestSectionConstants.Desk] : sections).SelectMany(x => x.MemberNames).ToList();

    [Fact]
    public void CheckSchedule_AcceptsAValidEmailAndAValidChatDigest()
    {
        Assert.Empty(Problems());
        Assert.Empty(Problems(channel: DigestChannelConstants.Chat, chat: Guid.NewGuid(), sections: [DigestSectionConstants.Desk, DigestSectionConstants.Queues]));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(7)]
    public void CheckSchedule_RefusesADayOutsideSundayToSaturday(int day) => Assert.Contains("DayOfWeek", Problems(day: day));

    [Theory]
    [InlineData(-1)]
    [InlineData(24)]
    public void CheckSchedule_RefusesAnHourOutsideZeroToTwentyThree(int hour) => Assert.Contains("Hour", Problems(hour: hour));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Mars/Olympus_Mons")]
    public void CheckSchedule_RefusesABlankOrUnknownTimeZone(string? zone) => Assert.Contains("TimeZone", Problems(zone: zone));

    [Fact]
    public void CheckSchedule_ChatNeedsAChannel_AndNoSpread_AndNoRepeatsAndAtLeastOneSection()
    {
        Assert.Contains("ChatChannelId", Problems(channel: DigestChannelConstants.Chat, chat: null));
        Assert.Contains("Sections", Problems(channel: DigestChannelConstants.Chat, chat: Guid.NewGuid(), sections: [DigestSectionConstants.Spread]));
        Assert.Empty(Problems(channel: DigestChannelConstants.Email, sections: [DigestSectionConstants.Spread]));
        Assert.Contains("Sections", Problems(channel: DigestChannelConstants.Chat, chat: Guid.NewGuid(), sections: [DigestSectionConstants.BookedGp]));
        Assert.Empty(Problems(channel: DigestChannelConstants.Email, sections: [DigestSectionConstants.BookedGp]));
        Assert.Contains("Sections", Problems(sections: [DigestSectionConstants.Desk, DigestSectionConstants.Desk]));
        Assert.Contains("Sections", ScheduledDigestRules.CheckSchedule(1, 8, "UTC", DigestChannelConstants.Email, null, []).SelectMany(x => x.MemberNames));
        Assert.Contains("Channel", ScheduledDigestRules.CheckSchedule(1, 8, "UTC", (DigestChannelConstants)9, null, [DigestSectionConstants.Desk]).SelectMany(x => x.MemberNames));
    }

    // ---------- the slot ----------

    [Fact]
    public void CurrentSlot_IsTheLatestMondayEightOClock_InTheZonesOwnClock()
    {
        // Wednesday 2026-09-30 12:00 UTC is Wednesday 07:00 in Chicago (CDT, UTC-5). The latest Monday 08:00 Chicago is 2026-09-28 13:00 UTC.
        Assert.Equal(Utc(9, 28, 13), ScheduledDigestRules.CurrentSlotStartUtc(DayOfWeek.Monday, 8, Chicago, Utc(9, 30, 12)));
        Assert.Equal(Utc(9, 28, 8), ScheduledDigestRules.CurrentSlotStartUtc(DayOfWeek.Monday, 8, TimeZoneInfo.Utc, Utc(9, 30, 12)));
    }

    [Fact]
    public void CurrentSlot_OnTheSlotDay_IsTodayOnceTheHourHasCome_AndLastWeekBefore()
    {
        // Monday 2026-09-28 07:59 UTC is before the slot; 08:00 is the slot itself.
        Assert.Equal(Utc(9, 21, 8), ScheduledDigestRules.CurrentSlotStartUtc(DayOfWeek.Monday, 8, TimeZoneInfo.Utc, Utc(9, 28, 7, 59)));
        Assert.Equal(Utc(9, 28, 8), ScheduledDigestRules.CurrentSlotStartUtc(DayOfWeek.Monday, 8, TimeZoneInfo.Utc, Utc(9, 28, 8)));
    }

    [Fact]
    public void CurrentSlot_FollowsDaylightSavingTime()
    {
        // Chicago went back to standard time on 2026-11-01. Monday 2026-10-26 08:00 is CDT (13:00 UTC); Monday 2026-11-02 08:00 is CST (14:00 UTC).
        Assert.Equal(Utc(10, 26, 13), ScheduledDigestRules.CurrentSlotStartUtc(DayOfWeek.Monday, 8, Chicago, Utc(10, 30, 12)));
        Assert.Equal(Utc(11, 2, 14), ScheduledDigestRules.CurrentSlotStartUtc(DayOfWeek.Monday, 8, Chicago, Utc(11, 3, 12)));
    }

    [Fact]
    public void CurrentSlot_AnHourTheClocksSkip_IsTakenAnHourLater()
    {
        // 02:30 does not exist in Chicago on Sunday 2026-03-08; an hour of 2 is read as 03:00 CDT (08:00 UTC).
        var slot = ScheduledDigestRules.CurrentSlotStartUtc(DayOfWeek.Sunday, 2, Chicago, Utc(3, 8, 9));
        Assert.Equal(Utc(3, 8, 8), slot);
    }

    [Fact]
    public void NextSlot_IsAWeekLater_OnTheZonesOwnClock()
    {
        Assert.Equal(Utc(10, 5, 13), ScheduledDigestRules.NextSlotStartUtc(DayOfWeek.Monday, 8, Chicago, Utc(9, 28, 13)));
        // Across the end of daylight saving time the UTC gap is a week plus an hour.
        Assert.Equal(Utc(11, 2, 14), ScheduledDigestRules.NextSlotStartUtc(DayOfWeek.Monday, 8, Chicago, Utc(10, 26, 13)));
    }

    // ---------- once per slot ----------

    [Fact]
    public void DueSlot_IsTheCurrentSlot_WhenNotSentYetAndInsideTheCatchUpWindow()
    {
        var slot = Utc(9, 28, 8);
        Assert.Equal(slot, ScheduledDigestRules.DueSlot(DayOfWeek.Monday, 8, TimeZoneInfo.Utc, Utc(9, 28, 8, 5), null));
        Assert.Equal(slot, ScheduledDigestRules.DueSlot(DayOfWeek.Monday, 8, TimeZoneInfo.Utc, Utc(9, 28, 19, 59), Utc(9, 21, 8)));
    }

    [Fact]
    public void DueSlot_IsNullOnceTheSlotWasSentOrRecorded()
    {
        Assert.Null(ScheduledDigestRules.DueSlot(DayOfWeek.Monday, 8, TimeZoneInfo.Utc, Utc(9, 28, 8, 5), Utc(9, 28, 8)));
        Assert.Null(ScheduledDigestRules.DueSlot(DayOfWeek.Monday, 8, TimeZoneInfo.Utc, Utc(9, 28, 8, 20), Utc(9, 28, 8)));
    }

    [Fact]
    public void DueSlot_IsNullBeforeTheSlotAndAfterTheCatchUpWindow()
    {
        // Just before Monday 08:00 the current slot is last week's, long past the window.
        Assert.Null(ScheduledDigestRules.DueSlot(DayOfWeek.Monday, 8, TimeZoneInfo.Utc, Utc(9, 28, 7, 59), null));
        Assert.Null(ScheduledDigestRules.DueSlot(DayOfWeek.Monday, 8, TimeZoneInfo.Utc, Utc(9, 28, 20, 1), null));
        Assert.Null(ScheduledDigestRules.DueSlot(DayOfWeek.Monday, 8, TimeZoneInfo.Utc, Utc(9, 30, 12), null));
    }

    [Fact]
    public void NextSend_IsThePendingSlotWhenOneIsDue_ElseTheFollowingSlot()
    {
        Assert.Equal(Utc(9, 28, 8), ScheduledDigestRules.NextSendUtc(DayOfWeek.Monday, 8, TimeZoneInfo.Utc, Utc(9, 28, 8, 5), null));
        Assert.Equal(Utc(10, 5, 8), ScheduledDigestRules.NextSendUtc(DayOfWeek.Monday, 8, TimeZoneInfo.Utc, Utc(9, 28, 8, 5), Utc(9, 28, 8)));
        Assert.Equal(Utc(10, 5, 8), ScheduledDigestRules.NextSendUtc(DayOfWeek.Monday, 8, TimeZoneInfo.Utc, Utc(9, 30, 12), Utc(9, 28, 8)));
        Assert.Equal(Utc(10, 5, 8), ScheduledDigestRules.NextSendUtc(DayOfWeek.Monday, 8, TimeZoneInfo.Utc, Utc(9, 30, 12), null));
    }

    // ---------- wording ----------

    private static DeskModel Desk(decimal? target = null, bool personal = true) => new()
    {
        WeekStartsOn = new DateOnly(2026, 9, 28),
        Metrics =
        [
            new DeskMetricModel { Metric = DeskMetricConstants.Submittals, ThisWeek = 7, LastWeekToDate = 5, Target = target, TargetIsPersonal = personal },
            new DeskMetricModel { Metric = DeskMetricConstants.Interviews, ThisWeek = 2, LastWeekToDate = 3 },
            new DeskMetricModel { Metric = DeskMetricConstants.Offers, ThisWeek = 0, LastWeekToDate = 0 },
            new DeskMetricModel { Metric = DeskMetricConstants.Starts, ThisWeek = 1, LastWeekToDate = 1 },
        ],
    };

    private static QueueCountsModel Queues() => new()
    {
        Items =
        [
            new QueueCountModel { Kind = QueueKindConstants.AwaitingClient, Count = 3 },
            new QueueCountModel { Kind = QueueKindConstants.PastTarget, Count = 0 },
        ],
    };

    [Fact]
    public void DeskBlock_SaysThisWeekTheTargetAndLastWeekInWords()
    {
        var block = ScheduledDigestRules.DeskBlock(Desk(10, personal: true));

        Assert.Equal("My desk", block.Heading);
        Assert.Equal(["Submittals", "Interviews", "Offers", "Starts"], block.Lines.Select(x => x.Label));
        Assert.Equal("7 this week (your target 10, 70% of it); 5 at this point last week", block.Lines[0].Value);
        Assert.Equal("2 this week; 3 at this point last week", block.Lines[1].Value);
    }

    [Fact]
    public void DeskBlock_NamesATeamTarget_AndIgnoresAZeroTarget()
    {
        Assert.Contains("team target 12.5", ScheduledDigestRules.DeskBlock(Desk(12.5m, personal: false)).Lines[0].Value);
        Assert.DoesNotContain("target", ScheduledDigestRules.DeskBlock(Desk(0m)).Lines[0].Value);
    }

    [Fact]
    public void QueuesBlock_ListsEveryQueueTheOwnerMayWork_WithItsCount()
    {
        var block = ScheduledDigestRules.QueuesBlock(Queues());

        Assert.Equal([("Awaiting client", "3"), ("Past target", "0")], block.Lines.Select(x => (x.Label, x.Value)));
    }

    [Fact]
    public void QueuesBlock_SaysWhoseTicketsAreCounted_TeamByDefault_YoursForMine()
    {
        Assert.Equal("Team queue counts", ScheduledDigestRules.QueuesBlock(Queues()).Heading);
        Assert.Equal("Your queue counts", ScheduledDigestRules.QueuesBlock(new QueueCountsModel { Mine = true, Items = Queues().Items }).Heading);
    }

    [Fact]
    public void SpreadBlock_HasTheOwnersSpreadTheTargetAndTheAgencyFigureOnlyWhenThereIsOne()
    {
        var withTeam = ScheduledDigestRules.SpreadBlock(new DeskSpreadModel { MySpread = 4200.4m, MyAssignmentCount = 3, MyThinCount = 1, Target = 3000, TargetIsPersonal = false, TeamSpread = 15000 });
        Assert.Equal("$4,200 across 3 assignments (team target $3,000); 1 thin", withTeam.Lines[0].Value);
        Assert.Equal("$15,000", withTeam.Lines[1].Value);

        var alone = ScheduledDigestRules.SpreadBlock(new DeskSpreadModel { MySpread = 800, MyAssignmentCount = 1 });
        Assert.Single(alone.Lines);
        Assert.Equal("$800 across 1 assignment", alone.Lines[0].Value);
    }

    [Fact]
    public void BookedGpBlock_HasMyBookedGp_AndTheAgencyFigureWithUpsideAndExpectedOnlyWhenThereAreThey()
    {
        var full = ScheduledDigestRules.BookedGpBlock(new DeskBookedGpModel { Weeks = 13, MyContracted = 41230.4m, MyUpside = 4810m, MyAssignmentCount = 6, MyEndingCount = 3, TeamContracted = 150000, TeamUpside = 20000, TeamExpected = 158000, ExtensionRate = 0.4m });
        Assert.Equal(DigestSectionConstants.BookedGp, full.Section);
        Assert.Equal("GP booked, next 13 weeks", full.Heading);
        Assert.Equal("Booked, my assignments", full.Lines[0].Label);
        Assert.Equal("$41,230 across 6 assignments; $4,810 more if the 3 ending are extended", full.Lines[0].Value);
        Assert.Equal("Booked, the agency", full.Lines[1].Label);
        Assert.Equal("$150,000; $20,000 more if the ones ending are extended; expected $158,000", full.Lines[1].Value);

        var alone = ScheduledDigestRules.BookedGpBlock(new DeskBookedGpModel { Weeks = 13, MyContracted = 800, MyAssignmentCount = 1 });
        Assert.Single(alone.Lines);
        Assert.Equal("$800 across 1 assignment", alone.Lines[0].Value);
    }

    [Fact]
    public void Money_FormatsWithoutCents_AndKeepsTheSign()
    {
        Assert.Equal("$1,235", ScheduledDigestRules.Money(1234.56m));
        Assert.Equal("-$20", ScheduledDigestRules.Money(-20m));
        Assert.Equal("$0", ScheduledDigestRules.Money(0m));
    }

    [Fact]
    public void Email_HasAGreetingEachSectionAndALink_AndNoCandidateName()
    {
        var content = new DigestContent(new DateOnly(2026, 9, 28), [ScheduledDigestRules.DeskBlock(Desk(10)), ScheduledDigestRules.QueuesBlock(Queues())]);

        var body = ScheduledDigestRules.EmailBody("Ann", content, "https://app.test/desk");

        Assert.Equal("Your HireHub digest for the week of September 28", ScheduledDigestRules.Subject(content.WeekStartsOn));
        Assert.StartsWith("Hello Ann,", body);
        Assert.Contains("week of September 28", body);
        Assert.Contains("My desk\n  Submittals: 7 this week", body);
        Assert.Contains("Team queue counts\n  Awaiting client: 3", body);
        Assert.Contains("Open your desk: https://app.test/desk", body);
    }

    [Fact]
    public void Email_WithoutALink_SaysToOpenHireHub_AndAnEmptySectionSaysSo()
    {
        var content = new DigestContent(new DateOnly(2026, 9, 28), [ScheduledDigestRules.QueuesBlock(new QueueCountsModel())]);

        var body = ScheduledDigestRules.EmailBody("Ann", content, null);

        Assert.Contains("Nothing to show.", body);
        Assert.Contains("Open HireHub for the detail.", body);
    }

    [Fact]
    public void ChatMessage_HasOneFieldPerDeskLine_AndTheQueuesInOneField_AndNeverTheSpread()
    {
        var content = new DigestContent(new DateOnly(2026, 9, 28),
        [
            ScheduledDigestRules.DeskBlock(Desk(10)),
            ScheduledDigestRules.QueuesBlock(Queues()),
            ScheduledDigestRules.SpreadBlock(new DeskSpreadModel { MySpread = 4200, MyAssignmentCount = 3 }),
            ScheduledDigestRules.BookedGpBlock(new DeskBookedGpModel { Weeks = 13, MyContracted = 9000, MyAssignmentCount = 3 }),
        ]);

        var message = ScheduledDigestRules.ChatMessageFor("Ann Recruiter", content, "https://app.test/desk");

        Assert.Equal("Weekly digest: Ann Recruiter", message.Title);
        Assert.Equal("Week of September 28", message.Text);
        Assert.Equal("https://app.test/desk", message.LinkUrl);
        Assert.Equal(["Submittals", "Interviews", "Offers", "Starts", "Team queue counts"], message.Fields.Select(x => x.Label));
        Assert.Equal("Awaiting client 3, Past target 0", message.Fields.Single(x => x.Label == "Team queue counts").Value);
        Assert.DoesNotContain(message.Fields, x => x.Value.Contains('$') || x.Label.Contains("pread"));
        Assert.True(message.Fields.Count <= Nullref.HireHub.Services.Core.Features.Chat.Utilities.ChatPayloadBuilder.MaxFields);
    }

    [Theory]
    [InlineData(QueueKindConstants.NotContacted, "Not contacted")]
    [InlineData(QueueKindConstants.InterviewsNotScheduled, "Interviews not scheduled")]
    [InlineData(QueueKindConstants.EndingSoon, "Ending soon")]
    public void QueueLabel_UsesTheNamesThePageShows(QueueKindConstants kind, string label) => Assert.Equal(label, ScheduledDigestRules.QueueLabel(kind));
}
