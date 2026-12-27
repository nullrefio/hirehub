using System.ComponentModel.DataAnnotations;

namespace Nullref.HireHub.Services.Core.Tests.Filtering;

/// <summary>
/// FilterNodeModel.Validate(ValidationContext) directly, not through the .Validate() extension
/// (RequestValidationException-throwing pathway) — TicketListQueryModelTests and
/// SavedViewServiceTests cover that end-to-end. This is TIER0-CHUNK5-SPEC.md's first real
/// consumer of the ValidatableObjectExtensions.Validate() convention CONVENTIONS.md A5
/// documents — nothing in the codebase exercised custom cross-field Validate() overrides before
/// this chunk.
/// </summary>
public class FilterNodeTests
{
    private static List<ValidationResult> Validate(FilterNodeModel node) => node.Validate(new ValidationContext(node)).ToList();

    private static FilterNodeModel Compare(FilterFieldConstants field, FilterOperatorConstants op, string? value = null) => new()
    {
        NodeType = FilterNodeTypeConstants.Compare,
        Field = field,
        Operator = op,
        Value = value,
    };

    [Fact]
    public void Compare_Valid_HasNoErrors()
    {
        var node = Compare(FilterFieldConstants.AssignedToUserId, FilterOperatorConstants.Equals, Guid.NewGuid().ToString());
        Assert.Empty(Validate(node));
    }

    [Fact]
    public void Compare_MissingField_IsAnError()
    {
        var node = new FilterNodeModel { NodeType = FilterNodeTypeConstants.Compare, Operator = FilterOperatorConstants.Equals, Value = "x" };
        Assert.Contains(Validate(node), r => r.MemberNames.Contains(nameof(FilterNodeModel.Field)));
    }

    [Fact]
    public void Compare_MissingOperator_IsAnError()
    {
        var node = new FilterNodeModel { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.JobId, Value = "x" };
        Assert.Contains(Validate(node), r => r.MemberNames.Contains(nameof(FilterNodeModel.Operator)));
    }

    [Fact]
    public void Compare_ValueThatDoesNotParseAsFieldType_IsAnError()
    {
        var node = Compare(FilterFieldConstants.JobId, FilterOperatorConstants.Equals, "not-a-guid");
        Assert.Contains(Validate(node), r => r.MemberNames.Contains(nameof(FilterNodeModel.Value)));
    }

    [Fact]
    public void Compare_DateField_AcceptsGreaterThan()
    {
        var node = Compare(FilterFieldConstants.CreatedTimestamp, FilterOperatorConstants.GreaterThan, DateTime.UtcNow.ToString("O"));
        Assert.Empty(Validate(node));
    }

    [Fact]
    public void Compare_GuidField_RejectsGreaterThan()
    {
        var node = Compare(FilterFieldConstants.JobId, FilterOperatorConstants.GreaterThan, Guid.NewGuid().ToString());
        Assert.Contains(Validate(node), r => r.MemberNames.Contains(nameof(FilterNodeModel.Operator)));
    }

    [Fact]
    public void Compare_IsNull_OnNullableField_HasNoErrors()
    {
        var node = Compare(FilterFieldConstants.AssignedToUserId, FilterOperatorConstants.IsNull);
        Assert.Empty(Validate(node));
    }

    [Fact]
    public void Compare_IsNull_OnNonNullableField_IsAnError()
    {
        var node = Compare(FilterFieldConstants.JobId, FilterOperatorConstants.IsNull);
        Assert.Contains(Validate(node), r => r.MemberNames.Contains(nameof(FilterNodeModel.Operator)));
    }

    [Fact]
    public void Compare_InWithMultipleValidTokens_HasNoErrors()
    {
        var node = Compare(FilterFieldConstants.JobId, FilterOperatorConstants.In, $"{Guid.NewGuid()},{Guid.NewGuid()}");
        Assert.Empty(Validate(node));
    }

    [Fact]
    public void Compare_InWithOneInvalidToken_IsAnError()
    {
        var node = Compare(FilterFieldConstants.JobId, FilterOperatorConstants.In, $"{Guid.NewGuid()},not-a-guid");
        Assert.Contains(Validate(node), r => r.MemberNames.Contains(nameof(FilterNodeModel.Value)));
    }

    [Fact]
    public void Compare_EnumField_AcceptsStageKindName()
    {
        var node = Compare(FilterFieldConstants.CurrentStageKind, FilterOperatorConstants.Equals, nameof(StageKindConstants.Hired));
        Assert.Empty(Validate(node));
    }

    [Fact]
    public void And_WithNoClauses_IsAnError()
    {
        var node = new FilterNodeModel { NodeType = FilterNodeTypeConstants.And, Clauses = [] };
        Assert.Contains(Validate(node), r => r.MemberNames.Contains(nameof(FilterNodeModel.Clauses)));
    }

    [Fact]
    public void And_WithClausesAndAnExtraField_IsAnError()
    {
        var node = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.And,
            Clauses = [Compare(FilterFieldConstants.JobId, FilterOperatorConstants.Equals, Guid.NewGuid().ToString())],
            Field = FilterFieldConstants.JobId,
        };
        Assert.Contains(Validate(node), r => r.MemberNames.Contains(nameof(FilterNodeModel.NodeType)));
    }

    [Fact]
    public void And_WithTwoValidClauses_HasNoErrors()
    {
        var node = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.And,
            Clauses =
            [
                Compare(FilterFieldConstants.JobId, FilterOperatorConstants.Equals, Guid.NewGuid().ToString()),
                Compare(FilterFieldConstants.CandidateId, FilterOperatorConstants.Equals, Guid.NewGuid().ToString()),
            ],
        };
        Assert.Empty(Validate(node));
    }

    [Fact]
    public void Not_WithTwoClauses_IsAnError()
    {
        var node = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.Not,
            Clauses =
            [
                Compare(FilterFieldConstants.JobId, FilterOperatorConstants.Equals, Guid.NewGuid().ToString()),
                Compare(FilterFieldConstants.CandidateId, FilterOperatorConstants.Equals, Guid.NewGuid().ToString()),
            ],
        };
        Assert.Contains(Validate(node), r => r.MemberNames.Contains(nameof(FilterNodeModel.Clauses)));
    }

    [Fact]
    public void StageHistory_WithNeitherStageIdNorStageKind_IsAnError()
    {
        var node = new FilterNodeModel { NodeType = FilterNodeTypeConstants.StageHistory, HistoryMode = StageHistoryModeConstants.Was };
        Assert.Contains(Validate(node), r => r.MemberNames.Contains(nameof(FilterNodeModel.StageId)));
    }

    [Fact]
    public void StageHistory_WithBothStageIdAndStageKind_IsAnError()
    {
        var node = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.StageHistory,
            StageId = Guid.NewGuid(),
            StageKind = StageKindConstants.Hired,
            HistoryMode = StageHistoryModeConstants.Was,
        };
        Assert.Contains(Validate(node), r => r.MemberNames.Contains(nameof(FilterNodeModel.StageId)));
    }

    [Fact]
    public void StageHistory_Was_WithTimestampBounds_IsAnError()
    {
        var node = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.StageHistory,
            StageKind = StageKindConstants.Hired,
            HistoryMode = StageHistoryModeConstants.Was,
            OccurredAfter = DateTime.UtcNow,
        };
        Assert.Contains(Validate(node), r => r.MemberNames.Contains(nameof(FilterNodeModel.HistoryMode)));
    }

    [Fact]
    public void StageHistory_Was_HasNoErrors()
    {
        var node = new FilterNodeModel { NodeType = FilterNodeTypeConstants.StageHistory, StageKind = StageKindConstants.Hired, HistoryMode = StageHistoryModeConstants.Was };
        Assert.Empty(Validate(node));
    }

    [Fact]
    public void StageHistory_ChangedTo_WithAfterBeforeOccurredBefore_IsAnError()
    {
        var now = DateTime.UtcNow;
        var node = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.StageHistory,
            StageKind = StageKindConstants.Hired,
            HistoryMode = StageHistoryModeConstants.ChangedTo,
            OccurredAfter = now,
            OccurredBefore = now.AddDays(-1),
        };
        Assert.Contains(Validate(node), r => r.MemberNames.Contains(nameof(FilterNodeModel.OccurredAfter)));
    }

    [Fact]
    public void StageHistory_ChangedTo_WithValidBounds_HasNoErrors()
    {
        var now = DateTime.UtcNow;
        var node = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.StageHistory,
            StageId = Guid.NewGuid(),
            HistoryMode = StageHistoryModeConstants.ChangedTo,
            OccurredAfter = now.AddDays(-7),
            OccurredBefore = now,
        };
        Assert.Empty(Validate(node));
    }

    [Fact]
    public void ExceedingMaxNodeCount_IsAnError()
    {
        var clauses = Enumerable.Range(0, FilterNodeModel.MaxNodeCount)
            .Select(_ => Compare(FilterFieldConstants.JobId, FilterOperatorConstants.Equals, Guid.NewGuid().ToString()))
            .Cast<FilterNodeModel>()
            .ToList();
        var node = new FilterNodeModel { NodeType = FilterNodeTypeConstants.And, Clauses = clauses };

        Assert.Contains(Validate(node), r => r.MemberNames.Contains(nameof(FilterNodeModel.Clauses)) && r.ErrorMessage!.Contains("nodes"));
    }

    [Fact]
    public void ExceedingMaxDepth_IsAnError()
    {
        FilterNodeModel node = Compare(FilterFieldConstants.JobId, FilterOperatorConstants.Equals, Guid.NewGuid().ToString());
        for (var i = 0; i < FilterNodeModel.MaxDepth; i++)
            node = new FilterNodeModel { NodeType = FilterNodeTypeConstants.Not, Clauses = [node] };

        Assert.Contains(Validate(node), r => r.MemberNames.Contains(nameof(FilterNodeModel.Clauses)) && r.ErrorMessage!.Contains("nested"));
    }

    [Fact]
    public void WellFormedTree_WithinLimits_HasNoErrors()
    {
        var node = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.Or,
            Clauses =
            [
                new FilterNodeModel
                {
                    NodeType = FilterNodeTypeConstants.And,
                    Clauses =
                    [
                        Compare(FilterFieldConstants.CurrentStageKind, FilterOperatorConstants.Equals, nameof(StageKindConstants.Active)),
                        Compare(FilterFieldConstants.AssignedToUserId, FilterOperatorConstants.IsNotNull),
                    ],
                },
                new FilterNodeModel { NodeType = FilterNodeTypeConstants.StageHistory, StageKind = StageKindConstants.Hired, HistoryMode = StageHistoryModeConstants.Was },
            ],
        };
        Assert.Empty(Validate(node));
    }
}
