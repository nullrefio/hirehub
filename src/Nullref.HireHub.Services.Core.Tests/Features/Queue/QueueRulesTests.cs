using Nullref.HireHub.Services.Core.Features.Queue.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Queue;

/// <summary>Chunk 60b: the pure half of the queues: the fixed numbers, the order and the sentences.</summary>
public class QueueRulesTests
{
    private static readonly DateTime Now = new(2026, 9, 30, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void NotContacted_IsTwentyFourHours_FromCreation()
    {
        Assert.Equal(Now.AddHours(-24), QueueRules.NotContactedCutoff(Now));
        Assert.Equal(Now.AddHours(24), QueueRules.NotContactedDueAt(Now));
    }

    [Theory]
    [InlineData(null, 24)]
    [InlineData(0, 1)]
    [InlineData(48, 48)]
    [InlineData(1000, 168)]
    public void FeedbackHours_AreClampedLikeTheReminderWorker(int? configured, int expected) => Assert.Equal(expected, QueueRules.FeedbackHours(configured));

    [Fact]
    public void Sort_PutsTheEarliestDueFirst_ThenNoDueTime_ThenTheLongestWaiting_ThenTheId()
    {
        var a = new Guid("00000000-0000-0000-0000-00000000000a");
        var b = new Guid("00000000-0000-0000-0000-00000000000b");
        var c = new Guid("00000000-0000-0000-0000-00000000000c");
        var d = new Guid("00000000-0000-0000-0000-00000000000d");
        var e = new Guid("00000000-0000-0000-0000-00000000000e");

        var sorted = QueueRules.Sort(
        [
            new QueueEntry(a, null, Now.AddDays(-1), ""),
            new QueueEntry(b, Now.AddDays(2), Now, ""),
            new QueueEntry(c, Now.AddDays(-3), Now, ""),
            new QueueEntry(d, null, Now.AddDays(-5), ""),
            new QueueEntry(e, Now.AddDays(2), Now, ""),
        ]);

        Assert.Equal([c, b, e, d, a], sorted.Select(x => x.TicketId));
    }

    [Fact]
    public void OnePerTicket_KeepsTheWorstEntry()
    {
        var ticket = Guid.NewGuid();

        var one = Assert.Single(QueueRules.OnePerTicket(
        [
            new QueueEntry(ticket, Now.AddDays(-1), Now, "later"),
            new QueueEntry(ticket, Now.AddDays(-4), Now, "worst"),
            new QueueEntry(ticket, null, Now, "no clock"),
        ]));

        Assert.Equal("worst", one.Detail);
    }

    [Theory]
    [InlineData(0, "1m")]
    [InlineData(20, "20m")]
    [InlineData(59, "59m")]
    [InlineData(60, "1h")]
    [InlineData(23 * 60 + 59, "23h")]
    [InlineData(24 * 60, "1d")]
    [InlineData(74 * 60, "3d")]
    [InlineData(-5, "1m")]
    public void Span_IsMinutesHoursOrDays(int minutes, string expected) => Assert.Equal(expected, QueueRules.Span(TimeSpan.FromMinutes(minutes)));

    [Fact]
    public void OnlyInterviewAndOnsiteStagesCountAsInterviewStages()
    {
        Assert.True(QueueRules.IsInterviewMilestone(StageMilestoneConstants.Interview));
        Assert.True(QueueRules.IsInterviewMilestone(StageMilestoneConstants.Onsite));
        Assert.False(QueueRules.IsInterviewMilestone(StageMilestoneConstants.Screen));
        Assert.False(QueueRules.IsInterviewMilestone(StageMilestoneConstants.Offer));
    }

    [Fact]
    public void Sentences_AreShortAndContainNoRate()
    {
        Assert.Equal("Sent to Dana Whitfield 3d ago, no reply", QueueRules.AwaitingClientDetail(" Dana Whitfield ", Now.AddHours(-74), Now));
        Assert.Equal("Sent 3d ago, no reply", QueueRules.AwaitingClientDetail(null, Now.AddHours(-74), Now));
        Assert.Equal("Phone screen: 2d past its 4-day target", QueueRules.PastTargetDetail("Phone screen", 4, Now.AddDays(-2), Now));
        Assert.Equal("1 interviewer has not submitted feedback; the interview ended 5h ago", QueueRules.FeedbackDetail(1, Now.AddHours(-5), Now));
        Assert.Equal("2 interviewers have not submitted feedback; the interview ended 1d ago", QueueRules.FeedbackDetail(2, Now.AddDays(-1), Now));
        Assert.Equal("RN licence expires in 12d", QueueRules.CredentialDetail("RN licence", 12, 0));
        Assert.Equal("RN licence expires today (and 2 more)", QueueRules.CredentialDetail("RN licence", 0, 2));
        Assert.Equal("RN licence expired 3d ago", QueueRules.CredentialDetail("RN licence", -3, 0));
        Assert.Equal("Assignment ends today", QueueRules.EndingDetail(0));
        Assert.Equal("Assignment ends in 9d", QueueRules.EndingDetail(9));
    }

    [Fact]
    public void DayStart_IsMidnightUtc() => Assert.Equal(new DateTime(2026, 10, 14, 0, 0, 0, DateTimeKind.Utc), QueueRules.DayStartUtc(new DateOnly(2026, 10, 14)));
}
