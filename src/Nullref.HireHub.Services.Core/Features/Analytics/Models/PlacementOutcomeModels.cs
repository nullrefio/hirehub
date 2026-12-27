namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>One calendar month of the fall-off trend (the tile's sparkline): the placements due to start in the month and, unless the month is under the minimum sample size, how many fell off.</summary>
public class FallOffMonthModel : AbstractValidatableModel, IModel
{
    /// <summary>The first day of the calendar month.</summary>
    [Required]
    public DateOnly MonthStart { get; set; }

    /// <summary>N: assignments whose planned start date is in the month and not after today. Always filled.</summary>
    [Required]
    public int DueToStart { get; set; }

    /// <summary>Null when <see cref="IsSuppressed"/>.</summary>
    public int? FallOffs { get; set; }

    /// <summary>0 to 1, three decimal places; null when <see cref="IsSuppressed"/>.</summary>
    public decimal? Rate { get; set; }

    /// <summary>True when <see cref="DueToStart"/> is below the minimum sample size: only N is shown (drawn as a gap, "&lt;5" in the table).</summary>
    [Required]
    public bool IsSuppressed { get; set; }
}

/// <summary>One cell of "who called it off, and why": the fall-offs of one party for one reason, split by before and after the start. <see cref="CancelledBy"/> null is "Unknown" (rows from before Chunk 67a), never guessed.</summary>
public class FallOffPartyRowModel : AbstractValidatableModel, IModel
{
    public AssignmentCancelledByConstants? CancelledBy { get; set; }

    /// <summary>Clinician, Facility, Agency or Unknown.</summary>
    [Required]
    public string Label { get; set; } = string.Empty;

    public Guid? ReasonId { get; set; }

    /// <summary>The reason's name, or "Unknown" when none was recorded.</summary>
    [Required]
    public string ReasonName { get; set; } = string.Empty;

    /// <summary>Cancelled before the start.</summary>
    [Required]
    public int BeforeStart { get; set; }

    /// <summary>Ended early, during the assignment.</summary>
    [Required]
    public int AfterStart { get; set; }
}

/// <summary>One recruiter, client or specialty of the fall-off report, or the single "Unassigned" / "Unknown" row.</summary>
public class FallOffGroupRowModel : AbstractValidatableModel, IModel
{
    /// <summary>The recruiter or client id as text, or the specialty; null on the "Unassigned" / "Unknown" row.</summary>
    public string? Key { get; set; }

    [Required]
    public string Label { get; set; } = string.Empty;

    /// <summary>N. Always filled, also when the row is suppressed.</summary>
    [Required]
    public int DueToStart { get; set; }

    public int? BeforeStart { get; set; }

    public int? AfterStart { get; set; }

    /// <summary>0 to 1, three decimal places; null when suppressed.</summary>
    public decimal? Rate { get; set; }

    [Required]
    public bool IsSuppressed { get; set; }
}

/// <summary>
/// <c>GET analytics/fall-offs</c> (Chunk 67a): "How many placements fall off, who calls them off, and why?" A fall-off is an assignment cancelled before it started or ended early. The rate is fall-offs over the assignments due to start in the range
/// (planned start date in the range and not after today, cancelled ones included). A report, month or group under the minimum sample size keeps <see cref="DueToStart"/> and nothing else. Counts only: no rates of pay, no names.
/// </summary>
public class FallOffReportModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateOnly From { get; set; }

    [Required]
    public DateOnly To { get; set; }

    /// <summary>recruiter, client or specialty.</summary>
    [Required]
    public string GroupBy { get; set; } = string.Empty;

    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>True when the whole report is under the minimum sample size: then only <see cref="DueToStart"/> is filled and <see cref="ByParty"/> is empty.</summary>
    [Required]
    public bool IsSuppressed { get; set; }

    [Required]
    public int DueToStart { get; set; }

    public int? FallOffs { get; set; }

    public int? BeforeStart { get; set; }

    public int? AfterStart { get; set; }

    /// <summary>0 to 1, three decimal places; null when suppressed or nothing was due.</summary>
    public decimal? Rate { get; set; }

    /// <summary>One sentence, built on the server: "12 of 140 placements due to start fell off (8.6%): 7 before the start, 5 during. Facilities called off the most (6)."</summary>
    [Required]
    public string Summary { get; set; } = string.Empty;

    /// <summary>The 12 calendar months ending with the month of <see cref="To"/>, whatever <see cref="From"/> is (the tile's trend).</summary>
    [Required]
    public List<FallOffMonthModel> Months { get; set; } = [];

    [Required]
    public List<FallOffPartyRowModel> ByParty { get; set; } = [];

    [Required]
    public List<FallOffGroupRowModel> Groups { get; set; } = [];
}

/// <summary>One facility of the evaluation report: how clinicians rated their placement there. Under the minimum sample size only <see cref="RatedCount"/> is shown (<see cref="IsSuppressed"/>). Staff-only data (Chunk 67b, decision 9).</summary>
public class FacilityRatingRowModel : AbstractValidatableModel, IModel
{
    /// <summary>Null on the single "Unknown facility" row: evaluations of assignments with no facility record.</summary>
    public Guid? FacilityId { get; set; }

    /// <summary>The facility name, or "Unknown facility".</summary>
    [Required]
    public string FacilityName { get; set; } = string.Empty;

    public string? ClientName { get; set; }

    /// <summary>N: the evaluations with a rating (1-5) recorded in the range. Always filled.</summary>
    [Required]
    public int RatedCount { get; set; }

    /// <summary>Mean rating, one decimal; null when suppressed.</summary>
    public decimal? AverageRating { get; set; }

    /// <summary>0 to 1, three decimals: of the evaluations that answered "would take them back", the share that said yes. Null when suppressed or nobody answered.</summary>
    public decimal? WouldRehireRate { get; set; }

    /// <summary>Evaluations in the range with a Do Not Return set at any time (cleared ones included); null when suppressed.</summary>
    public int? DoNotReturnCount { get; set; }

    /// <summary>True when <see cref="RatedCount"/> is below the minimum sample size: only N is shown ("&lt;5" in the table).</summary>
    [Required]
    public bool IsSuppressed { get; set; }
}

/// <summary>One recruiter (or the "Unassigned" row) of the Do Not Return rate: of the placements that started in the range, how many have a Do Not Return set. Under the minimum sample size only <see cref="Placements"/> is shown.</summary>
public class DnrRateRowModel : AbstractValidatableModel, IModel
{
    /// <summary>Null on the "Unassigned" row.</summary>
    public Guid? RecruiterUserId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>N: non-cancelled assignments that started in the range, credited to this recruiter at their start date. Always filled.</summary>
    [Required]
    public int Placements { get; set; }

    /// <summary>Placements with an evaluation that has a Do Not Return set at any time; null when suppressed.</summary>
    public int? DoNotReturns { get; set; }

    /// <summary>0 to 1, three decimals; null when suppressed.</summary>
    public decimal? Rate { get; set; }

    [Required]
    public bool IsSuppressed { get; set; }
}

/// <summary>
/// <c>GET analytics/evaluations</c> (Chunk 67b): "Which facilities do clinicians rate well, and whose placements end up Do Not Return?" Facility ratings cover the evaluations recorded in the range (both sources); the Do Not Return rate by recruiter covers placements that started in the range.
/// A row under the minimum sample size keeps its N and nothing else. Staff-only: no candidate, Integration API or Mobile API contract carries any of it.
/// </summary>
public class EvaluationReportModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateOnly From { get; set; }

    [Required]
    public DateOnly To { get; set; }

    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>Up to two sentences built on the server: "38 ratings across 9 facilities, 4.3 on average; the facility would take the clinician back in 84% of answers."</summary>
    [Required]
    public string Summary { get; set; } = string.Empty;

    /// <summary>Highest average rating first, rows under the minimum last.</summary>
    [Required]
    public List<FacilityRatingRowModel> Facilities { get; set; } = [];

    [Required]
    public List<DnrRateRowModel> Recruiters { get; set; } = [];
}
