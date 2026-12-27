namespace Nullref.HireHub.Services.Core.Features.Demographic.Models;

public class SubmitDemographicModel : AbstractValidatableModel, IModel
{
    /// <summary>Opaque to this layer - the candidate's raw self-identification answers, stored
    /// verbatim as CandidateDemographic.ResponsesJson (TIER0-CHUNK3-SPEC.md §5). This chunk does
    /// not validate it against a form definition - that's the deferred versioned-form system.</summary>
    [Required]
    public string ResponsesJson { get; set; } = string.Empty;
}

public class DemographicAggregateModel : AbstractValidatableModel, IModel
{
    [Required]
    public string GroupByKey { get; set; } = string.Empty;

    /// <summary>Value -> candidate count, minimum cell size 5, complementary suppression applied
    /// (TIER0-CHUNK3-SPEC.md §8/FEATURES.md §8.4). A suppressed group's count is folded into
    /// "Other" rather than shown on its own.</summary>
    public Dictionary<string, int> Counts { get; set; } = [];

    [Required]
    public int TotalAnswered { get; set; }
}
