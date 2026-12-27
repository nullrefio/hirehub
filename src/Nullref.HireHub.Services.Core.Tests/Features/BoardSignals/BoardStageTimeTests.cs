using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

/// <summary>Chunk 52a -- the pure stage-time rules. Target 4 days: Within below 4, AtTarget from 4 up to and including 6 (1.5 x target), Over beyond.</summary>
public class BoardStageTimeTests
{
    private static readonly DateTime Now = new(2026, 9, 30, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(3.0, BoardStageTimeStateConstants.Within)]          // target - 1
    [InlineData(3.999, BoardStageTimeStateConstants.Within)]
    [InlineData(4.0, BoardStageTimeStateConstants.AtTarget)]        // target
    [InlineData(5.0, BoardStageTimeStateConstants.AtTarget)]
    [InlineData(6.0, BoardStageTimeStateConstants.AtTarget)]        // 1.5 x target
    [InlineData(6.001, BoardStageTimeStateConstants.Over)]
    [InlineData(7.0, BoardStageTimeStateConstants.Over)]            // 1.5 x target + 1
    [InlineData(0.0, BoardStageTimeStateConstants.Within)]
    public void State_ActiveStageWithATarget_FollowsTheBoundaries(double days, BoardStageTimeStateConstants expected)
        => Assert.Equal(expected, BoardStageTime.State(StageKindConstants.Active, 4, days));

    [Fact]
    public void State_HalfDayTargetBoundaries_UseTheExactFactor()
    {
        // target 3: 1.5 x target is 4.5
        Assert.Equal(BoardStageTimeStateConstants.AtTarget, BoardStageTime.State(StageKindConstants.Active, 3, 4.5));
        Assert.Equal(BoardStageTimeStateConstants.Over, BoardStageTime.State(StageKindConstants.Active, 3, 5.0));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-2)]
    public void State_NoUsableTarget_IsNoTarget(int? target)
        => Assert.Equal(BoardStageTimeStateConstants.NoTarget, BoardStage(target));

    private static BoardStageTimeStateConstants BoardStage(int? target) => BoardStageTime.State(StageKindConstants.Active, target, 100);

    [Theory]
    [InlineData(StageKindConstants.Hired)]
    [InlineData(StageKindConstants.Rejected)]
    [InlineData(StageKindConstants.Withdrawn)]
    [InlineData(StageKindConstants.OnHold)]
    public void State_NonActiveKinds_AreNoTargetEvenWhenFarOver(StageKindConstants kind)
        => Assert.Equal(BoardStageTimeStateConstants.NoTarget, BoardStageTime.State(kind, 4, 100));

    [Fact]
    public void Days_AreFractional_WholeDaysAreCutDown_AndNeverNegative()
    {
        var entered = Now.AddDays(-2).AddHours(-18);

        Assert.Equal(2.75, BoardStageTime.Days(entered, Now), 6);
        Assert.Equal(2, BoardStageTime.WholeDays(entered, Now));
        Assert.Equal(0, BoardStageTime.Days(Now.AddDays(1), Now));
        Assert.Equal(0, BoardStageTime.WholeDays(Now.AddDays(1), Now));
    }

    [Fact]
    public void State_FromDates_MatchesState_FromDays()
    {
        Assert.Equal(BoardStageTimeStateConstants.AtTarget, BoardStageTime.State(StageKindConstants.Active, 4, Now.AddDays(-6), Now));
        Assert.Equal(BoardStageTimeStateConstants.Over, BoardStageTime.State(StageKindConstants.Active, 4, Now.AddDays(-7), Now));
    }

    [Fact]
    public void IsStalled_IsTheSlaRule_LooserThanOver()
    {
        // The SLA report's "stalled" is Active kind, a target, and MORE days than the target.
        Assert.False(BoardStageTime.IsStalled(StageKindConstants.Active, 4, 4.0));
        Assert.True(BoardStageTime.IsStalled(StageKindConstants.Active, 4, 4.001));
        Assert.False(BoardStageTime.IsStalled(StageKindConstants.Active, null, 100));
        Assert.False(BoardStageTime.IsStalled(StageKindConstants.OnHold, 4, 100));
        Assert.False(BoardStageTime.IsStalled(StageKindConstants.Rejected, 4, 100));

        // Every Over card is stalled; an AtTarget card past the target is stalled but not Over.
        Assert.True(BoardStageTime.IsStalled(StageKindConstants.Active, 4, 5.0));
        Assert.Equal(BoardStageTimeStateConstants.AtTarget, BoardStageTime.State(StageKindConstants.Active, 4, 5.0));
    }

    [Fact]
    public void StateConstants_AreAValueEnum_WithDisplayAndDescriptionOnEveryMember()
    {
        foreach (var member in Enum.GetValues<BoardStageTimeStateConstants>())
        {
            var field = typeof(BoardStageTimeStateConstants).GetField(member.ToString())!;
            Assert.NotNull(field.GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.DisplayAttribute), false).SingleOrDefault());
            Assert.NotNull(field.GetCustomAttributes(typeof(System.ComponentModel.DescriptionAttribute), false).SingleOrDefault());
        }

        Assert.Equal(0, (int)BoardStageTimeStateConstants.NoTarget);
        Assert.Equal(1, (int)BoardStageTimeStateConstants.Within);
        Assert.Equal(2, (int)BoardStageTimeStateConstants.AtTarget);
        Assert.Equal(3, (int)BoardStageTimeStateConstants.Over);
    }
}
