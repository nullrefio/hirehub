using Nullref.HireHub.Services.Core.Filtering;

namespace Nullref.HireHub.Services.Core.Tests.Filtering;

/// <summary>
/// TicketFilterEvaluator against real Ticket/TicketStageTransition rows in the InMemory
/// provider (TIER0-CHUNK5-SPEC.md §6/§11) — every FilterOperatorConstants value, both
/// StageHistoryModeConstants values, And/Or/Not composition, and the WasSkipped-inclusion rule.
/// </summary>
public class TicketFilterEvaluatorTests : TestBase
{
    private readonly ITicketFilterEvaluator _evaluator = new TicketFilterEvaluator();
    private readonly Guid _stageActive;
    private readonly Guid _stageHired;
    private readonly Guid _userA = Guid.NewGuid();
    private readonly Guid _userB = Guid.NewGuid();
    private readonly Guid _ticketAssignedToA;
    private readonly Guid _ticketUnassigned;

    public TicketFilterEvaluatorTests()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var stages = context.PipelineStage.OrderBy(x => x.Ordinal).ToList();
        _stageActive = stages[0].Id; // New(0), Kind = Active
        _stageHired = stages[4].Id; // Hired(4), Kind = Hired

        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();

        var assigned = new TenantEntity.Ticket
        {
            PortalToken = OpaqueTokenGenerator.Generate(),
            Title = "Assigned",
            CandidateId = candidate.Id,
            JobId = job.Id,
            CurrentStageId = _stageActive,
            AssignedToUserId = _userA,
            CurrentStageEnteredAt = DateTime.UtcNow.AddDays(-10),
        };
        var unassigned = new TenantEntity.Ticket
        {
            PortalToken = OpaqueTokenGenerator.Generate(),
            Title = "Unassigned",
            CandidateId = candidate.Id,
            JobId = job.Id,
            CurrentStageId = _stageActive,
            AssignedToUserId = null,
            CurrentStageEnteredAt = DateTime.UtcNow,
        };
        context.Ticket.AddRange(assigned, unassigned);
        context.SaveChanges();

        // A skipped-through Hired transition on the "assigned" ticket, dated a week ago — proves
        // StageHistory does NOT exclude WasSkipped rows (TIER0-CHUNK5-SPEC.md §6's deliberate
        // deviation from §3.2's funnel-counting rule).
        context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
        {
            TicketId = assigned.Id,
            FromStageId = _stageActive,
            ToStageId = _stageHired,
            OccurredAt = DateTime.UtcNow.AddDays(-7),
            WasSkipped = true,
        });
        context.SaveChanges();

        _ticketAssignedToA = assigned.Id;
        _ticketUnassigned = unassigned.Id;
    }

    private List<TenantEntity.Ticket> Apply(FilterNodeModel node)
    {
        using var context = OpenTenantContext();
        var query = _evaluator.Apply(context.Ticket.AsNoTracking(), node, context).GetAwaiter().GetResult();
        return query.ToList();
    }

    private static FilterNodeModel Compare(FilterFieldConstants field, FilterOperatorConstants op, string? value = null) => new()
    {
        NodeType = FilterNodeTypeConstants.Compare,
        Field = field,
        Operator = op,
        Value = value,
    };

    [Fact]
    public void NullNode_ReturnsEverything()
    {
        Assert.Equal(2, Apply(null!).Count);
    }

    [Fact]
    public void Equals_MatchesTheAssignedTicketOnly()
    {
        var result = Apply(Compare(FilterFieldConstants.AssignedToUserId, FilterOperatorConstants.Equals, _userA.ToString()));
        Assert.Equal([_ticketAssignedToA], result.Select(x => x.Id));
    }

    [Fact]
    public void NotEquals_ExcludesTheAssignedTicket()
    {
        // AssignedToUserId is nullable — proves BuildConstant's Nullable<Guid> wrap doesn't throw
        // and that null != someGuid is handled (the unassigned ticket has AssignedToUserId
        // null, which NotEquals correctly treats as "not equal to userA").
        var result = Apply(Compare(FilterFieldConstants.AssignedToUserId, FilterOperatorConstants.NotEquals, _userA.ToString()));
        Assert.Equal([_ticketUnassigned], result.Select(x => x.Id));
    }

    [Fact]
    public void IsNull_MatchesTheUnassignedTicket()
    {
        var result = Apply(Compare(FilterFieldConstants.AssignedToUserId, FilterOperatorConstants.IsNull));
        Assert.Equal([_ticketUnassigned], result.Select(x => x.Id));
    }

    [Fact]
    public void IsNotNull_MatchesTheAssignedTicket()
    {
        var result = Apply(Compare(FilterFieldConstants.AssignedToUserId, FilterOperatorConstants.IsNotNull));
        Assert.Equal([_ticketAssignedToA], result.Select(x => x.Id));
    }

    [Fact]
    public void In_MatchesEitherListedUser()
    {
        var result = Apply(Compare(FilterFieldConstants.AssignedToUserId, FilterOperatorConstants.In, $"{_userA},{_userB}"));
        Assert.Equal([_ticketAssignedToA], result.Select(x => x.Id));
    }

    [Fact]
    public void GreaterThan_OnDateField_MatchesTheMoreRecentTicket()
    {
        var result = Apply(Compare(FilterFieldConstants.CurrentStageEnteredAt, FilterOperatorConstants.GreaterThan, DateTime.UtcNow.AddDays(-1).ToString("O")));
        Assert.Equal([_ticketUnassigned], result.Select(x => x.Id));
    }

    [Fact]
    public void LessThan_OnDateField_MatchesTheOlderTicket()
    {
        var result = Apply(Compare(FilterFieldConstants.CurrentStageEnteredAt, FilterOperatorConstants.LessThan, DateTime.UtcNow.AddDays(-1).ToString("O")));
        Assert.Equal([_ticketAssignedToA], result.Select(x => x.Id));
    }

    [Fact]
    public void CurrentStageKind_MatchesBothTicketsOnTheirSharedActiveStage()
    {
        var result = Apply(Compare(FilterFieldConstants.CurrentStageKind, FilterOperatorConstants.Equals, nameof(StageKindConstants.Active)));
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void And_CombinesBothClauses()
    {
        var node = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.And,
            Clauses =
            [
                Compare(FilterFieldConstants.CurrentStageKind, FilterOperatorConstants.Equals, nameof(StageKindConstants.Active)),
                Compare(FilterFieldConstants.AssignedToUserId, FilterOperatorConstants.IsNotNull),
            ],
        };
        Assert.Equal([_ticketAssignedToA], Apply(node).Select(x => x.Id));
    }

    [Fact]
    public void Or_CombinesBothClauses()
    {
        var node = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.Or,
            Clauses =
            [
                Compare(FilterFieldConstants.AssignedToUserId, FilterOperatorConstants.Equals, _userA.ToString()),
                Compare(FilterFieldConstants.AssignedToUserId, FilterOperatorConstants.IsNull),
            ],
        };
        Assert.Equal(2, Apply(node).Count);
    }

    [Fact]
    public void Not_InvertsTheClause()
    {
        var node = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.Not,
            Clauses = [Compare(FilterFieldConstants.AssignedToUserId, FilterOperatorConstants.IsNull)],
        };
        Assert.Equal([_ticketAssignedToA], Apply(node).Select(x => x.Id));
    }

    [Fact]
    public void StageHistory_Was_IncludesWasSkippedRows()
    {
        // The assigned ticket has a WasSkipped=true transition into Hired. StageHistory.Was
        // must still match it — see this class's constructor comment and
        // TicketFilterEvaluator.BuildStageHistory's own doc comment.
        var node = new FilterNodeModel { NodeType = FilterNodeTypeConstants.StageHistory, StageKind = StageKindConstants.Hired, HistoryMode = StageHistoryModeConstants.Was };
        Assert.Equal([_ticketAssignedToA], Apply(node).Select(x => x.Id));
    }

    [Fact]
    public void StageHistory_ChangedTo_WithOccurredAfterExcludingTheRow_MatchesNothing()
    {
        var node = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.StageHistory,
            StageKind = StageKindConstants.Hired,
            HistoryMode = StageHistoryModeConstants.ChangedTo,
            OccurredAfter = DateTime.UtcNow.AddDays(-1),
        };
        Assert.Empty(Apply(node));
    }

    [Fact]
    public void StageHistory_ChangedTo_WithOccurredAfterIncludingTheRow_MatchesTheTicket()
    {
        var node = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.StageHistory,
            StageKind = StageKindConstants.Hired,
            HistoryMode = StageHistoryModeConstants.ChangedTo,
            OccurredAfter = DateTime.UtcNow.AddDays(-30),
        };
        Assert.Equal([_ticketAssignedToA], Apply(node).Select(x => x.Id));
    }

    [Fact]
    public void StageHistory_ByStageId_MatchesTheSameRowAsByStageKind()
    {
        var node = new FilterNodeModel { NodeType = FilterNodeTypeConstants.StageHistory, StageId = _stageHired, HistoryMode = StageHistoryModeConstants.Was };
        Assert.Equal([_ticketAssignedToA], Apply(node).Select(x => x.Id));
    }
}
