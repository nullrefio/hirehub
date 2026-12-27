using Nullref.Common.ModelBases.Models;

namespace Nullref.HireHub.Infrastructure;

/// <summary>
/// The wire/validated shape of the structured filter AST (TIER0-CHUNK5-SPEC.md §4,
/// FEATURES.md §3.7) — one flat class with a NodeType discriminator, not a polymorphic
/// hierarchy — five node shapes don't justify a custom JsonConverter, and System.Text.Json
/// round-trips this with no converter at all. Used as an ad-hoc, unsaved filter
/// (TicketListQueryModel.FilterAst) and as what SavedViewModel exposes over the API.
///
/// Named "...Model" and lives in Infrastructure per CONVENTIONS.md Amendment A11: this is the
/// object sent over the HTTP API, never a database object. The persisted shape,
/// TenantDataContext.Entity.FilterNode, is a separate, self-contained, validation-free POCO
/// declared directly in the TenantDataContext project (see that class's own doc comment) —
/// SavedView.FilterAst is that entity-local type, translated to/from this one via
/// SavedView's ToModel()/ToEntity() extension methods, the same way every other entity/model
/// pair in this codebase is translated.
///
/// Validate() is called automatically as part of validating whatever model holds this node
/// (ValidatableObjectExtensions.Validate walks every IValidatableObject-typed property and every
/// List&lt;T&gt; of one) — a caller never calls FilterNodeModel.Validate() directly. Because that walk
/// visits every node in the tree, not just the root, the depth/size cap below is checked from
/// every node's own position; redundant for non-root nodes, but never wrong, and simpler than
/// threading a root-only flag through the walk.
/// </summary>
public class FilterNodeModel : AbstractValidatableModel, IModel
{
    /// <summary>TIER0-CHUNK5-SPEC.md §0 Decision 10 — a denial-of-service guard, not a product
    /// setting: an enormous or deeply nested AST becomes a correlated-subquery-per-node LINQ
    /// expression, which is a real query-planner risk. Not tenant-configurable.</summary>
    public const int MaxNodeCount = 40;

    public const int MaxDepth = 6;

    [Required]
    public FilterNodeTypeConstants NodeType { get; set; }

    /// <summary>And/Or: one or more clauses. Not: exactly one. Compare/StageHistory: must be
    /// null.</summary>
    public List<FilterNodeModel>? Clauses { get; set; }

    /// <summary>Compare only.</summary>
    public FilterFieldConstants? Field { get; set; }

    /// <summary>Compare only.</summary>
    public FilterOperatorConstants? Operator { get; set; }

    /// <summary>Compare only. Meaning depends on Operator and Field: a single value for most
    /// operators, a comma-separated list for In, ignored entirely for IsNull/IsNotNull.</summary>
    public string? Value { get; set; }

    /// <summary>StageHistory only. Mutually exclusive with StageKind — exactly one of the two
    /// must be set.</summary>
    public Guid? StageId { get; set; }

    /// <summary>StageHistory only. Mutually exclusive with StageId.</summary>
    public StageKindConstants? StageKind { get; set; }

    /// <summary>StageHistory only, required.</summary>
    public StageHistoryModeConstants? HistoryMode { get; set; }

    /// <summary>StageHistory + ChangedTo only. Was carries no timestamp bounds at all — see
    /// StageHistoryModeConstants.</summary>
    public DateTime? OccurredAfter { get; set; }

    /// <summary>StageHistory + ChangedTo only.</summary>
    public DateTime? OccurredBefore { get; set; }

    /// <summary>Fields that are FilterFieldConstants values compared by Guid equality/In.
    /// GreaterThan/LessThan/*OrEqual are rejected against these (implementation-time addition,
    /// not literally in TIER0-CHUNK5-SPEC.md's text: ordering a Guid or an enum by
    /// GreaterThan/LessThan is meaningless and was left ambiguous by the spec, so this closes
    /// the gap the same way TIER0-CHUNK4-SPEC.md's CandidateService fix closed one — see
    /// Services.Core/AGENTS.md).</summary>
    private static readonly HashSet<FilterFieldConstants> GuidFields =
    [
        FilterFieldConstants.AssignedToUserId,
        FilterFieldConstants.CurrentStageId,
        FilterFieldConstants.JobId,
        FilterFieldConstants.CandidateId,
        FilterFieldConstants.ClientId,
        FilterFieldConstants.FacilityId,
    ];

    private static readonly HashSet<FilterFieldConstants> DateFields =
    [
        FilterFieldConstants.CreatedTimestamp,
        FilterFieldConstants.ModifiedTimestamp,
        FilterFieldConstants.CurrentStageEnteredAt,
    ];

    /// <summary>Only Value enums (currently just CurrentStageKind → StageKindConstants) — the
    /// eventual second enum-backed field would join this set, not get its own bespoke branch.</summary>
    private static readonly HashSet<FilterFieldConstants> EnumFields =
    [
        FilterFieldConstants.CurrentStageKind,
    ];

    /// <summary>The only field FilterOperatorConstants.IsNull/IsNotNull may target, because it's
    /// the only nullable field FilterFieldConstants currently lists.</summary>
    /// <summary>Chunk 53c: LicensedIn compares against US state codes ("TX", or "TX,OR" with In). Only equality operators make sense; whether the code is a real state is the evaluator's business (an
    /// unknown code simply matches nobody), here it only has to look like one.</summary>
    private static readonly HashSet<FilterFieldConstants> StateFields =
    [
        FilterFieldConstants.LicensedIn,
    ];

    /// <summary>Chunk 68c: WithinMilesOf compares straight-line miles. Only LessThanOrEqual (lives that close) and GreaterThan (lives farther away) make sense. Value is whole miles 1 to 1000 ("50"), or miles from a ZIP ("50@97201").</summary>
    private static readonly HashSet<FilterFieldConstants> DistanceFields =
    [
        FilterFieldConstants.WithinMilesOf,
    ];

    public const int MaxFilterMiles = 1000;

    private static readonly System.Text.RegularExpressions.Regex DistanceValue = new(@"^(\d{1,4})(@\d{5})?$", System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly HashSet<FilterFieldConstants> NullableFields =
    [
        FilterFieldConstants.AssignedToUserId,
        FilterFieldConstants.ClientId,
        FilterFieldConstants.FacilityId,
    ];

    private static readonly HashSet<FilterOperatorConstants> OrderingOperators =
    [
        FilterOperatorConstants.GreaterThan,
        FilterOperatorConstants.LessThan,
        FilterOperatorConstants.GreaterThanOrEqual,
        FilterOperatorConstants.LessThanOrEqual,
    ];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        switch (NodeType)
        {
            case FilterNodeTypeConstants.And:
            case FilterNodeTypeConstants.Or:
                if (Clauses == null || Clauses.Count == 0)
                    yield return new ValidationResult($"{NodeType} requires at least one clause.", [nameof(Clauses)]);
                foreach (var result in ValidateOnlyClausesSet())
                    yield return result;
                break;

            case FilterNodeTypeConstants.Not:
                if (Clauses == null || Clauses.Count != 1)
                    yield return new ValidationResult("Not requires exactly one clause.", [nameof(Clauses)]);
                foreach (var result in ValidateOnlyClausesSet())
                    yield return result;
                break;

            case FilterNodeTypeConstants.Compare:
                foreach (var result in ValidateCompare())
                    yield return result;
                break;

            case FilterNodeTypeConstants.StageHistory:
                foreach (var result in ValidateStageHistory())
                    yield return result;
                break;

            default:
                yield return new ValidationResult($"Unrecognised {nameof(NodeType)}: {NodeType}.", [nameof(NodeType)]);
                break;
        }

        var (count, depth) = MeasureSubtree();
        if (count > MaxNodeCount)
            yield return new ValidationResult($"This filter has {count} nodes; the maximum is {MaxNodeCount}.", [nameof(Clauses)]);
        if (depth > MaxDepth)
            yield return new ValidationResult($"This filter is nested {depth} levels deep; the maximum is {MaxDepth}.", [nameof(Clauses)]);
    }

    private IEnumerable<ValidationResult> ValidateOnlyClausesSet()
    {
        if (Field != null || Operator != null || Value != null || StageId != null || StageKind != null ||
            HistoryMode != null || OccurredAfter != null || OccurredBefore != null)
            yield return new ValidationResult($"{NodeType} may only set {nameof(Clauses)}.", [nameof(NodeType)]);
    }

    private IEnumerable<ValidationResult> ValidateCompare()
    {
        if (Clauses != null || StageId != null || StageKind != null || HistoryMode != null ||
            OccurredAfter != null || OccurredBefore != null)
            yield return new ValidationResult("Compare may only set Field, Operator and Value.", [nameof(NodeType)]);

        if (Field == null)
        {
            yield return new ValidationResult("Compare requires Field.", [nameof(Field)]);
            yield break;
        }

        if (Operator == null)
        {
            yield return new ValidationResult("Compare requires Operator.", [nameof(Operator)]);
            yield break;
        }

        var field = Field.Value;
        var op = Operator.Value;

        if (op is FilterOperatorConstants.IsNull or FilterOperatorConstants.IsNotNull)
        {
            if (!NullableFields.Contains(field))
                yield return new ValidationResult($"{op} is only valid against a nullable field ({string.Join(", ", NullableFields)}).", [nameof(Operator)]);
            yield break; // Value is ignored entirely for these two operators.
        }

        if (DistanceFields.Contains(field))
        {
            if (op is not (FilterOperatorConstants.LessThanOrEqual or FilterOperatorConstants.GreaterThan))
                yield return new ValidationResult($"{field} only supports {FilterOperatorConstants.LessThanOrEqual} and {FilterOperatorConstants.GreaterThan}.", [nameof(Operator)]);
        }
        else if (OrderingOperators.Contains(op) && !DateFields.Contains(field))
            yield return new ValidationResult($"{op} is only valid against a date field ({string.Join(", ", DateFields)}).", [nameof(Operator)]);

        if (string.IsNullOrWhiteSpace(Value))
        {
            yield return new ValidationResult($"{op} requires Value.", [nameof(Value)]);
            yield break;
        }

        var tokens = op == FilterOperatorConstants.In
            ? Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            : [Value];

        if (tokens.Length == 0)
        {
            yield return new ValidationResult("In requires at least one value.", [nameof(Value)]);
            yield break;
        }

        foreach (var token in tokens)
        {
            if (!TryParseFieldValue(field, token))
            {
                yield return new ValidationResult($"'{token}' is not a valid value for {field}.", [nameof(Value)]);
                break;
            }
        }
    }

    private static bool TryParseFieldValue(FilterFieldConstants field, string token)
    {
        if (GuidFields.Contains(field)) return Guid.TryParse(token, out _);
        if (DateFields.Contains(field)) return DateTime.TryParse(token, out _);
        if (EnumFields.Contains(field)) return Enum.TryParse<StageKindConstants>(token, ignoreCase: true, out _);
        if (DistanceFields.Contains(field))
        {
            var match = DistanceValue.Match(token);
            return match.Success && int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) is >= 1 and <= MaxFilterMiles;
        }
        if (StateFields.Contains(field)) return token.Length == 2 && char.IsAsciiLetter(token[0]) && char.IsAsciiLetter(token[1]);
        return false;
    }

    private IEnumerable<ValidationResult> ValidateStageHistory()
    {
        if (Clauses != null || Field != null || Operator != null || Value != null)
            yield return new ValidationResult("StageHistory may only set StageId/StageKind, HistoryMode, OccurredAfter, OccurredBefore.", [nameof(NodeType)]);

        if ((StageId == null) == (StageKind == null))
            yield return new ValidationResult("StageHistory requires exactly one of StageId or StageKind.", [nameof(StageId), nameof(StageKind)]);

        if (HistoryMode == null)
        {
            yield return new ValidationResult("StageHistory requires HistoryMode.", [nameof(HistoryMode)]);
            yield break;
        }

        if (HistoryMode == StageHistoryModeConstants.Was)
        {
            if (OccurredAfter != null || OccurredBefore != null)
                yield return new ValidationResult("Was carries no timestamp bounds — use ChangedTo instead.", [nameof(HistoryMode)]);
        }
        else if (OccurredAfter != null && OccurredBefore != null && OccurredAfter >= OccurredBefore)
        {
            yield return new ValidationResult("OccurredAfter must be earlier than OccurredBefore.", [nameof(OccurredAfter), nameof(OccurredBefore)]);
        }
    }

    private (int Count, int Depth) MeasureSubtree()
    {
        if (Clauses == null || Clauses.Count == 0) return (1, 1);

        var childMeasures = Clauses.Select(c => c.MeasureSubtree()).ToList();
        return (1 + childMeasures.Sum(m => m.Count), 1 + childMeasures.Max(m => m.Depth));
    }
}
