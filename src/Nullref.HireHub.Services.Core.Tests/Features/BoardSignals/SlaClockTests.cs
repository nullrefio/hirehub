using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

/// <summary>Chunk 60a -- the pure SLA clock rules: the stage clock (calendar days from the stage entry) and the submittal reply clock (hours from the send), and the three states with their boundaries.</summary>
public class SlaClockTests
{
    private static readonly DateTime Now = new(2026, 10, 9, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void StageDueAt_IsTheEntryTimePlusTargetCalendarDays()
        => Assert.Equal(new DateTime(2026, 10, 12, 9, 30, 0, DateTimeKind.Utc), SlaClock.StageDueAt(StageKindConstants.Active, 3, new DateTime(2026, 10, 9, 9, 30, 0, DateTimeKind.Utc)));

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    public void StageDueAt_AStageWithoutAUsableTarget_HasNoClock(int? target)
        => Assert.Null(SlaClock.StageDueAt(StageKindConstants.Active, target, Now));

    [Theory]
    [InlineData(StageKindConstants.OnHold)]
    [InlineData(StageKindConstants.Hired)]
    [InlineData(StageKindConstants.Rejected)]
    [InlineData(StageKindConstants.Withdrawn)]
    public void StageDueAt_OnHoldAndClosedStages_AreIgnoredEvenWithATarget(StageKindConstants kind)
        => Assert.Null(SlaClock.StageDueAt(kind, 4, Now));

    [Fact]
    public void StageDueAt_ANonsenseTarget_DoesNotOverflow()
        => Assert.Equal(Now.AddDays(SlaClock.MaxTargetDays), SlaClock.StageDueAt(StageKindConstants.Active, int.MaxValue, Now));

    [Theory]
    [InlineData(SubmittalStatusConstants.Sent, true)]
    [InlineData(SubmittalStatusConstants.ClientReviewing, true)]
    [InlineData(SubmittalStatusConstants.InterviewRequested, false)]
    [InlineData(SubmittalStatusConstants.Accepted, false)]
    [InlineData(SubmittalStatusConstants.Declined, false)]
    [InlineData(SubmittalStatusConstants.Withdrawn, false)]
    public void SubmittalDueAt_OnlyAWaitingSubmittalHasAClock(SubmittalStatusConstants status, bool hasClock)
        => Assert.Equal(hasClock ? Now.AddHours(24) : null, SlaClock.SubmittalDueAt(status, Now, 24));

    [Fact]
    public void SubmittalDueAt_ANonPositiveWindow_FallsBackToTheDefault()
        => Assert.Equal(Now.AddHours(48), SlaClock.SubmittalDueAt(SubmittalStatusConstants.Sent, Now, 0));

    [Theory]
    [InlineData(-25 * 60, BoardDueStateConstants.OnTrack)]      // 25 hours left
    [InlineData(-24 * 60, BoardDueStateConstants.OnTrack)]      // exactly 24 hours left is still on track
    [InlineData(-24 * 60 + 1, BoardDueStateConstants.DueSoon)]  // 23h59m left
    [InlineData(-60, BoardDueStateConstants.DueSoon)]
    [InlineData(0, BoardDueStateConstants.DueSoon)]             // exactly at the due moment is not yet late
    [InlineData(1, BoardDueStateConstants.Late)]                // one minute past
    [InlineData(60 * 24 * 2, BoardDueStateConstants.Late)]
    public void State_FollowsTheBoundaries(int minutesPastDue, BoardDueStateConstants expected)
        => Assert.Equal(expected, SlaClock.State(Now.AddMinutes(-minutesPastDue), Now));

    [Fact]
    public void StateOrNull_NoDueTime_IsNull()
    {
        Assert.Null(SlaClock.StateOrNull(null, Now));
        Assert.Equal(BoardDueStateConstants.Late, SlaClock.StateOrNull(Now.AddSeconds(-1), Now));
    }
}
