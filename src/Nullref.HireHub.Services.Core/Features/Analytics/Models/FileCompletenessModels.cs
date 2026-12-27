namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>One item of a personnel file that was not held on every day worked in the month (Chunk 70): which component, which credential type when the item is one specific type, and why.</summary>
public class FileGapModel : AbstractValidatableModel, IModel
{
    [Required]
    public FileComponentConstants Component { get; set; }

    /// <summary>The credential type when the gap is about one type (a required credential, or a role with a single type); null for a role with several types or none.</summary>
    public Guid? CredentialTypeId { get; set; }

    /// <summary>What to show: the credential type's name, else the component's name ("Background check").</summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public FileGapConstants Gap { get; set; }

    /// <summary>The expiry date of the credential the gap rests on (expired, lapsed during the month); null otherwise.</summary>
    public DateOnly? ExpiresOn { get; set; }
}

/// <summary>One placement of the selected month whose personnel file was not complete (Chunk 70), the work list of the report. Names a person, so it is only returned to a caller who may view candidates.</summary>
public class IncompleteFileModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid AssignmentId { get; set; }

    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string CandidateName { get; set; } = string.Empty;

    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    public string? FacilityName { get; set; }

    [Required]
    public FileCompletenessAssignmentTypeConstants AssignmentType { get; set; }

    [Required]
    public DateOnly StartDate { get; set; }

    [Required]
    public DateOnly EndDate { get; set; }

    [Required]
    public List<FileGapModel> Gaps { get; set; } = [];
}

/// <summary>One assignment type in one month (Chunk 70). <see cref="Denominator"/> is always filled; <see cref="Numerator"/> and <see cref="Rate"/> are null when the denominator is under the minimum sample size (<see cref="IsSuppressed"/>).</summary>
public class FileCompletenessStratumModel : AbstractValidatableModel, IModel
{
    [Required]
    public FileCompletenessAssignmentTypeConstants AssignmentType { get; set; }

    /// <summary>"Per diem" or "Travel".</summary>
    [Required]
    public string Label { get; set; } = string.Empty;

    /// <summary>"HCSS-6" (per diem) or "HCSS-7" (travel); only filled when the company shows the measure IDs.</summary>
    public string? MeasureId { get; set; }

    /// <summary>Clinical placements of the month: assignments with at least one day worked in it.</summary>
    [Required]
    public int Denominator { get; set; }

    /// <summary>Placements whose file held every component on every day worked; null when suppressed.</summary>
    public int? Numerator { get; set; }

    /// <summary>Numerator divided by denominator (0 to 1); null when suppressed or when there is no placement.</summary>
    public decimal? Rate { get; set; }

    [Required]
    public bool IsSuppressed { get; set; }
}

/// <summary>One month of the trend (Chunk 70): the two strata, per diem first, then travel.</summary>
public class FileCompletenessMonthModel : AbstractValidatableModel, IModel
{
    /// <summary>The first day of the month.</summary>
    [Required]
    public DateOnly Month { get; set; }

    /// <summary>False for the current month: it counts the days worked up to today only.</summary>
    [Required]
    public bool IsMonthComplete { get; set; }

    [Required]
    public List<FileCompletenessStratumModel> Strata { get; set; } = [];
}

/// <summary>Placements of the selected month whose employment type is neither per diem nor travel: counted here, in neither measure (Chunk 70).</summary>
public class FileCompletenessUnclassifiedModel : AbstractValidatableModel, IModel
{
    [Required]
    public int Count { get; set; }

    /// <summary>The distinct employment texts with their counts, most common first: "Permanent (3)". "Not set" stands for a blank one.</summary>
    [Required]
    public List<string> EmploymentTypes { get; set; } = [];
}

/// <summary>
/// <c>GET analytics/file-completeness</c> (Chunk 70): the share of travel and per diem placements of a month whose personnel file held the job's required credentials, a competency record and a background check on every day worked
/// (the shape of the Joint Commission measures HCSS-6 and HCSS-7), with a 12-month trend ending with the month and the incomplete files of the month.
/// </summary>
public class FileCompletenessReportModel : AbstractValidatableModel, IModel
{
    /// <summary>Always Activity: it counts the placements of a month.</summary>
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    /// <summary>The first day of the selected month.</summary>
    [Required]
    public DateOnly Month { get; set; }

    /// <summary>False for the current month ("so far").</summary>
    [Required]
    public bool IsMonthComplete { get; set; }

    /// <summary>The company shows the Joint Commission measure IDs; <see cref="FileCompletenessStratumModel.MeasureId"/> is filled only then.</summary>
    [Required]
    public bool ShowMeasureIds { get; set; }

    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>The selected month's strata: per diem, then travel.</summary>
    [Required]
    public List<FileCompletenessStratumModel> Strata { get; set; } = [];

    /// <summary>Twelve months, oldest first, ending with the selected month.</summary>
    [Required]
    public List<FileCompletenessMonthModel> Trend { get; set; } = [];

    [Required]
    public FileCompletenessUnclassifiedModel Unclassified { get; set; } = new();

    /// <summary>The names of the credential types that count as a competency record (including retired ones); empty means none is set up.</summary>
    [Required]
    public List<string> CompetencyTypeNames { get; set; } = [];

    /// <summary>The names of the credential types that count as a background check; empty means none is set up.</summary>
    [Required]
    public List<string> BackgroundCheckTypeNames { get; set; } = [];

    /// <summary>True when placements on a confidential job the caller may not see were left out.</summary>
    [Required]
    public bool ExcludesConfidential { get; set; }

    /// <summary>True when the caller may also view candidates: only then is <see cref="IncompleteFiles"/> filled, because it names people.</summary>
    [Required]
    public bool CanViewFiles { get; set; }

    [Required]
    public List<IncompleteFileModel> IncompleteFiles { get; set; } = [];
}
