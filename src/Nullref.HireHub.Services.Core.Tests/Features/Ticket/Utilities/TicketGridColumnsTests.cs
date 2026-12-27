using Nullref.HireHub.Services.Core.Features.BoardSignals.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Ticket.Utilities;

/// <summary>Chunk 59a: the grid's column vocabulary, the sort parser and the four built-in chips.</summary>
public class TicketGridColumnsTests
{
    [Theory]
    [InlineData("candidate", "candidate", false)]
    [InlineData("stage:desc", "stage", true)]
    [InlineData("STAGE:DESC", "stage", true)]
    [InlineData("daysInStage:asc", "daysInStage", false)]
    [InlineData(" job ", "job", false)]
    public void ParseOrder_AcceptsASortableColumnWithAnOptionalDirection(string text, string column, bool descending)
        => Assert.Equal((column, descending), TicketGridColumns.ParseOrder(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("readiness")]
    [InlineData("stage:up")]
    [InlineData("stage:desc:more")]
    [InlineData("cf:11111111-1111-1111-1111-111111111111")]
    public void ParseOrder_RejectsAnythingElse(string? text) => Assert.Null(TicketGridColumns.ParseOrder(text));

    [Fact]
    public void EverySortableColumn_IsABuiltInColumn_AndTheDefaultsAreToo()
    {
        Assert.All(TicketGridColumns.Sortable, x => Assert.Contains(x, TicketGridColumns.BuiltIn));
        Assert.All(TicketGridColumns.Default, x => Assert.Contains(x, TicketGridColumns.BuiltIn));
        Assert.Equal(TicketGridColumns.Candidate, TicketGridColumns.Default[0]);
        Assert.NotNull(TicketGridColumns.ParseOrder(TicketGridColumns.DefaultOrder));
    }

    [Fact]
    public void Due_IsASortableBuiltInColumn_ButNotInTheDefaultSet()
    {
        Assert.Contains(TicketGridColumns.Due, TicketGridColumns.BuiltIn);
        Assert.DoesNotContain(TicketGridColumns.Due, TicketGridColumns.Default);
        Assert.Equal((TicketGridColumns.Due, false), TicketGridColumns.ParseOrder(TicketGridColumns.DueFirstOrder));
        Assert.Equal("due:desc", TicketGridColumns.NormalizeOrder("due:desc"));
        Assert.True(TicketGridColumns.IsKnown("due"));
    }

    [Fact]
    public void CustomFieldKeys_RoundTrip()
    {
        var id = Guid.NewGuid();

        Assert.True(TicketGridColumns.TryCustomField(TicketGridColumns.CustomField(id), out var parsed));
        Assert.Equal(id, parsed);
        Assert.True(TicketGridColumns.IsKnown(TicketGridColumns.CustomField(id)));
        Assert.False(TicketGridColumns.TryCustomField("cf:" + Guid.Empty, out _));
        Assert.False(TicketGridColumns.IsKnown("cf:"));
    }

    [Fact]
    public void NormalizeColumns_PutsCandidateFirst_AndNullMeansDefault()
    {
        Assert.Null(TicketGridColumns.NormalizeColumns(null));
        Assert.Null(TicketGridColumns.NormalizeColumns([]));
        Assert.Equal(["candidate", "stage", "job"], TicketGridColumns.NormalizeColumns(["stage", "candidate", "job"]));
        Assert.Equal(["candidate", "stage"], TicketGridColumns.NormalizeColumns(["stage"]));
    }

    private static BoardCardSignalsModel Signals(BoardStageTimeStateConstants state = BoardStageTimeStateConstants.Within, int unread = 0, bool overdue = false, int? expected = null, int? submitted = null)
        => new() { StageTimeState = state, UnreadMessageCount = unread, FeedbackOverdue = overdue, FeedbackExpected = expected, FeedbackSubmitted = submitted };

    [Theory]
    [InlineData(BoardStageTimeStateConstants.Within, false)]
    [InlineData(BoardStageTimeStateConstants.NoTarget, false)]
    [InlineData(BoardStageTimeStateConstants.AtTarget, true)]
    [InlineData(BoardStageTimeStateConstants.Over, true)]
    public void PastTarget_IsAtTargetOrOver(BoardStageTimeStateConstants state, bool expected)
        => Assert.Equal(expected, TicketGridChipRules.Matches(TicketGridChipConstants.PastTarget, Signals(state), null, Guid.NewGuid()));

    [Fact]
    public void WaitingOnMe_NeedsAnUnreadMessage()
    {
        Assert.False(TicketGridChipRules.Matches(TicketGridChipConstants.WaitingOnMe, Signals(), null, Guid.NewGuid()));
        Assert.True(TicketGridChipRules.Matches(TicketGridChipConstants.WaitingOnMe, Signals(unread: 2), null, Guid.NewGuid()));
    }

    [Fact]
    public void FeedbackDue_IsOverdue_OrFewerSubmittedThanExpected()
    {
        var me = Guid.NewGuid();
        Assert.False(TicketGridChipRules.Matches(TicketGridChipConstants.FeedbackDue, Signals(), null, me));
        Assert.True(TicketGridChipRules.Matches(TicketGridChipConstants.FeedbackDue, Signals(overdue: true), null, me));
        Assert.True(TicketGridChipRules.Matches(TicketGridChipConstants.FeedbackDue, Signals(expected: 3, submitted: 1), null, me));
        Assert.False(TicketGridChipRules.Matches(TicketGridChipConstants.FeedbackDue, Signals(expected: 3, submitted: 3), null, me));
    }

    [Fact]
    public void MyTickets_IsAnAssigneeTest_AndNeedsNoSignals()
    {
        var me = Guid.NewGuid();
        Assert.False(TicketGridChipRules.NeedsSignals(TicketGridChipConstants.MyTickets));
        Assert.True(TicketGridChipRules.NeedsSignals(TicketGridChipConstants.PastTarget));
        Assert.True(TicketGridChipRules.Matches(TicketGridChipConstants.MyTickets, Signals(), me, me));
        Assert.False(TicketGridChipRules.Matches(TicketGridChipConstants.MyTickets, Signals(), Guid.NewGuid(), me));
        Assert.False(TicketGridChipRules.Matches(TicketGridChipConstants.MyTickets, Signals(), null, me));
    }
}
