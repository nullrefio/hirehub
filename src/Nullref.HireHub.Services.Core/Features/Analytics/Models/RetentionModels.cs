namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>One cell of the retention triangle: of the clinicians whose first start was in the cohort month, how many had an assignment covering at least one day of the month <see cref="Offset"/> months later.</summary>
public class RetentionCellModel : AbstractValidatableModel, IModel
{
    /// <summary>0 for the cohort month itself, up to the number of months from the cohort to the current month.</summary>
    [Required]
    public int Offset { get; set; }

    [Required]
    public int Retained { get; set; }

    /// <summary>0 to 1, three decimal places.</summary>
    [Required]
    public decimal Rate { get; set; }

    /// <summary>True for the current calendar month: the month is not over, so the figure is "to date".</summary>
    [Required]
    public bool IsPartial { get; set; }
}

/// <summary>One cohort: the clinicians whose first start was in a calendar month. Under the minimum sample size the size and the cells are withheld (<see cref="IsSuppressed"/>, "&lt;5" in the table).</summary>
public class RetentionCohortModel : AbstractValidatableModel, IModel
{
    /// <summary>The first day of the cohort's calendar month.</summary>
    [Required]
    public DateOnly CohortMonth { get; set; }

    /// <summary>Clinicians in the cohort; null when <see cref="IsSuppressed"/>.</summary>
    public int? Size { get; set; }

    [Required]
    public bool IsSuppressed { get; set; }

    /// <summary>Offsets 0 up to the current month (the triangle stops at today); empty when suppressed.</summary>
    [Required]
    public List<RetentionCellModel> Cells { get; set; } = [];
}

/// <summary>Ended assignments in the range and how many were followed by another start of the same clinician within the window. Under the minimum sample size only <see cref="Ended"/> is shown.</summary>
public class RedeployRateRowModel : AbstractValidatableModel, IModel
{
    /// <summary>N: assignments that ended (before today) in the range. Always filled.</summary>
    [Required]
    public int Ended { get; set; }

    public int? Redeployed { get; set; }

    /// <summary>0 to 1, three decimal places; null when suppressed.</summary>
    public decimal? Rate { get; set; }

    [Required]
    public bool IsSuppressed { get; set; }
}

/// <summary>A redeploy rate for one recruiter (the "Unassigned" row has a null key) or specialty (the "Unknown" row has a null key).</summary>
public class RedeployRateGroupRowModel : AbstractValidatableModel, IModel
{
    /// <summary>The recruiter id as text or the specialty; null on the "Unassigned" / "Unknown" row.</summary>
    public string? Key { get; set; }

    [Required]
    public string Label { get; set; } = string.Empty;

    [Required]
    public int Ended { get; set; }

    public int? Redeployed { get; set; }

    public decimal? Rate { get; set; }

    [Required]
    public bool IsSuppressed { get; set; }
}

/// <summary>
/// <c>GET analytics/retention-cohorts</c> (Chunk 67c): "Do clinicians come back?" Cohorts are the months of a clinician's first start (the last <see cref="Months"/> calendar months, the current one included); a clinician is one person by e-mail, else by candidate.
/// The redeploy rate covers assignments that ended in the range (before today): the share followed by another start of the same person within <see cref="WindowDays"/> days. Cancelled assignments are ignored. A cohort or row under the minimum sample size is reduced to its N.
/// </summary>
public class RetentionCohortReportModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateOnly Today { get; set; }

    [Required]
    public int Months { get; set; }

    [Required]
    public int WindowDays { get; set; }

    /// <summary>The redeploy range.</summary>
    [Required]
    public DateOnly From { get; set; }

    [Required]
    public DateOnly To { get; set; }

    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>Built on the server: "Of clinicians who first started in May, 62% were still on assignment or re-placed three months later; 41% of ended assignments were followed by another start within 30 days."</summary>
    [Required]
    public string Summary { get; set; } = string.Empty;

    /// <summary>Oldest cohort first.</summary>
    [Required]
    public List<RetentionCohortModel> Cohorts { get; set; } = [];

    [Required]
    public RedeployRateRowModel Redeploy { get; set; } = new();

    [Required]
    public List<RedeployRateGroupRowModel> RedeployByRecruiter { get; set; } = [];

    [Required]
    public List<RedeployRateGroupRowModel> RedeployBySpecialty { get; set; } = [];
}

/// <summary>One clinician of the lifetime table. A named list, so there is no small-N rule; the confidential-job filter applies.</summary>
public class ClinicianLtvRowModel : AbstractValidatableModel, IModel
{
    public Guid CandidateId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>Assignments that have started (cancelled ones are ignored).</summary>
    [Required]
    public int Assignments { get; set; }

    /// <summary>Days worked to date over 7, one decimal.</summary>
    [Required]
    public decimal WeeksWorked { get; set; }

    [Required]
    public DateOnly FirstStart { get; set; }

    [Required]
    public DateOnly LastEnd { get; set; }

    /// <summary>Lifetime gross profit to date; null without ViewRates.</summary>
    public decimal? GrossProfit { get; set; }

    /// <summary>True when at least one worked day has no rates, so <see cref="GrossProfit"/> is a floor. Always false without ViewRates.</summary>
    [Required]
    public bool HasUnratedAssignments { get; set; }
}

/// <summary>
/// <c>GET analytics/clinician-ltv</c> (Chunk 67c): the top clinicians by lifetime gross profit. A caller without ViewRates gets the same table ranked by weeks on assignment, with no gross profit (200, not 403).
/// </summary>
public class ClinicianLtvReportModel : AbstractValidatableModel, IModel
{
    [Required]
    public bool CanViewRates { get; set; }

    [Required]
    public string Summary { get; set; } = string.Empty;

    [Required]
    public List<ClinicianLtvRowModel> Rows { get; set; } = [];
}
