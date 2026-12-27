using Nullref.HireHub.Services.Core.Features.TicketCompare.Utilities;

namespace Nullref.HireHub.Services.Core.Features.TicketCompare.Models;

/// <summary>Query of <c>GET tickets/compare</c> (Chunk 63f): the two to four tickets to put side by side, all on the same job.</summary>
public class TicketCompareQueryModel : IValidatableObject
{
    /// <summary>2 to 4 distinct ticket ids, on the same job. Repeat the parameter: <c>?ticketIds=a&amp;ticketIds=b</c>.</summary>
    public List<Guid> TicketIds { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var ids = TicketIds ?? [];
        if (ids.Count < TicketCompareRules.MinTickets || ids.Count > TicketCompareRules.MaxTickets || ids.Distinct().Count() != ids.Count || ids.Any(x => x == Guid.Empty))
            yield return new ValidationResult($"Pick {TicketCompareRules.MinTickets} to {TicketCompareRules.MaxTickets} different tickets to compare.", [nameof(TicketIds)]);
    }
}

/// <summary>
/// Two to four tickets on the same job as side-by-side columns (Chunk 63f, AGENCY-WORKFLOW-PLAN.md). Response-only. Every column holds only what the viewer already sees on the board, the ticket drawer and the Submittals list for that
/// ticket, and what they may not see is decided here, on the server: the rate presented needs ViewRates, licence states and availability need ViewCandidates, the scorecard averages need ViewScorecards (and, for an interviewer who has
/// not yet handed in their own scorecard, wait until they have). No demographic field, document, number or file is ever included.
/// </summary>
public class TicketCompareModel : IModel
{
    [Required]
    public DateTime GeneratedAt { get; set; }

    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    public string? ClientName { get; set; }

    /// <summary>True when the viewer may see rates: the <c>billRatePresented</c> / <c>payRatePresented</c> fields can hold a value. When false they are all null.</summary>
    [Required]
    public bool CanViewRates { get; set; }

    /// <summary>True when the viewer may read candidates tenant-wide: licence states and availability are filled. When false they are empty, which is not the same as the candidate having none.</summary>
    [Required]
    public bool CanViewCandidateFacts { get; set; }

    /// <summary>The job's scorecard attributes in the scorecard's own order (category, then attribute), the rows of the scorecard section. Empty when the job has no scorecard or the viewer may not see scorecards.</summary>
    [Required]
    public List<TicketCompareAttributeModel> ScorecardAttributes { get; set; } = [];

    /// <summary>The ratings are averaged on this scale: 1 is Strong No, 2 No, 3 Yes, 4 Strong Yes.</summary>
    [Required]
    public int ScaleMax { get; set; } = TicketCompareRules.ScaleMax;

    /// <summary>One column per ticket, in the order they were asked for.</summary>
    [Required]
    public List<TicketCompareColumnModel> Columns { get; set; } = [];
}

public class TicketCompareAttributeModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public string CategoryName { get; set; } = string.Empty;
}

public class TicketCompareColumnModel : IModel
{
    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string CandidateName { get; set; } = string.Empty;

    [Required]
    public string StageName { get; set; } = string.Empty;

    [Required]
    public StageKindConstants StageKind { get; set; }

    public string? AssignedToName { get; set; }

    /// <summary>Whole days in the current stage; null when the board shows no signals for the ticket (a closed card past the hide setting).</summary>
    public int? DaysInStage { get; set; }

    /// <summary>How many of the job's required credentials the candidate is ready for. Both null when the job requires none or the ticket is no longer live.</summary>
    public int? ReadinessRequired { get; set; }

    public int? ReadinessSatisfied { get; set; }

    /// <summary>The names of the required credentials that are not ready (never a number, document or file).</summary>
    [Required]
    public List<string> ReadinessMissing { get; set; } = [];

    /// <summary>The states the candidate holds a valid, verified licence for today (upper-case, sorted). Empty without ViewCandidates; see <see cref="TicketCompareModel.CanViewCandidateFacts"/>.</summary>
    [Required]
    public List<string> LicenceStates { get; set; } = [];

    /// <summary>Chunk 68a: where the candidate lives, "Gresham, OR" (home city and state; never the ZIP). Null when not recorded or without ViewCandidates; see <see cref="TicketCompareModel.CanViewCandidateFacts"/>.</summary>
    public string? HomeArea { get; set; }

    /// <summary>Chunk 68a: whole straight-line miles from the candidate's home ZIP centre to the job facility's ZIP centre (0 = same ZIP). Null when either point is unknown, or without ViewCandidates.</summary>
    public int? DistanceMiles { get; set; }

    /// <summary>The first day the candidate says they can start. Null when they have not said, or without ViewCandidates.</summary>
    public DateOnly? AvailableFrom { get; set; }

    /// <summary>Why this column has no scorecard figures: the viewer lacks ViewScorecards, or is an interviewer on this ticket who has not handed in their own scorecard yet. Null when the figures are shown (they may still be empty).</summary>
    public string? ScorecardWithheldReason { get; set; }

    /// <summary>How many submitted scorecards the figures come from.</summary>
    [Required]
    public int ScorecardCount { get; set; }

    /// <summary>Submitted scorecards whose overall recommendation is Yes or Strong Yes.</summary>
    [Required]
    public int RecommendYes { get; set; }

    /// <summary>Submitted scorecards whose overall recommendation is No or Strong No.</summary>
    [Required]
    public int RecommendNo { get; set; }

    /// <summary>The average per attribute (same order as <see cref="TicketCompareModel.ScorecardAttributes"/>), with the number of ratings it is made of. An attribute nobody rated has a null average.</summary>
    [Required]
    public List<TicketCompareAverageModel> Averages { get; set; } = [];

    /// <summary>Every submittal to a client, newest first.</summary>
    [Required]
    public List<TicketCompareSubmittalModel> Submittals { get; set; } = [];

    /// <summary>The bill rate of the newest submittal that has one. Always null without ViewRates (decided on the server).</summary>
    public decimal? BillRatePresented { get; set; }

    /// <summary>The pay rate of the newest submittal that has one. Always null without ViewRates.</summary>
    public decimal? PayRatePresented { get; set; }
}

public class TicketCompareAverageModel : IModel
{
    [Required]
    public Guid AttributeId { get; set; }

    /// <summary>1 to <see cref="TicketCompareModel.ScaleMax"/>, two decimals; null when nobody rated the attribute.</summary>
    public decimal? Average { get; set; }

    [Required]
    public int Ratings { get; set; }
}

public class TicketCompareSubmittalModel : IModel
{
    [Required]
    public DateTime SubmittedAt { get; set; }

    public string? ContactName { get; set; }

    [Required]
    public SubmittalStatusConstants Status { get; set; }
}
