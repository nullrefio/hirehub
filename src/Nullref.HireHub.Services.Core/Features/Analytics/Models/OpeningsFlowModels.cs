namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>One week (Monday to Sunday, UTC) of the openings-flow chart.</summary>
public class OpeningsFlowWeekModel : AbstractValidatableModel, IModel
{
    /// <summary>The Monday the week starts on.</summary>
    [Required]
    public DateOnly WeekStart { get; set; }

    /// <summary>Openings that became open (approved) this week.</summary>
    [Required]
    public int OpenedCount { get; set; }

    /// <summary>Openings filled by a hire this week.</summary>
    [Required]
    public int FilledCount { get; set; }

    /// <summary>Openings closed this week without a hire (cancelled requisitions and the like).</summary>
    [Required]
    public int ClosedUnfilledCount { get; set; }

    /// <summary>Openings that were open at the end of the week (the backlog).</summary>
    [Required]
    public int OpenBacklog { get; set; }

    /// <summary>True when the week has not ended yet, so its opened and filled counts are still growing.</summary>
    [Required]
    public bool IsPartial { get; set; }

    /// <summary>Chunk 63b: the mean age, in days with one decimal, of the openings that were open at the end of the week (their age counted from <c>OpenedAt</c> to that moment, or to now for the week still running). Null when no opening was open.</summary>
    public double? MeanOpenAgeDays { get; set; }
}

/// <summary>
/// <c>GET analytics/openings-flow</c> (Chunk 55d): "Are we keeping up?" Per week, how many openings opened, how many were filled and how many were open at the end of the week. Built from <c>Opening.OpenedAt</c>, <c>ClosedAt</c> and
/// <c>FilledByTicketId</c>. Counts of job openings, not of people, so the small-N rule does not apply.
/// </summary>
public class OpeningsFlowReportModel : AbstractValidatableModel, IModel
{
    /// <summary>Always Activity.</summary>
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    /// <summary>The Monday of the first week (the requested start, moved back to its Monday).</summary>
    [Required]
    public DateOnly From { get; set; }

    /// <summary>The last day requested; the last week is the week that contains it.</summary>
    [Required]
    public DateOnly To { get; set; }

    /// <summary>Openings already open when the first week began.</summary>
    [Required]
    public int StartingBacklog { get; set; }

    [Required]
    public int TotalOpened { get; set; }

    [Required]
    public int TotalFilled { get; set; }

    [Required]
    public int TotalClosedUnfilled { get; set; }

    /// <summary>Openings that were closed and opened again (a close stamped before the latest open). Only the latest open and no close are counted for them; the earlier open and close are not recorded.</summary>
    [Required]
    public int ReopenedCount { get; set; }

    /// <summary>Oldest week first.</summary>
    [Required]
    public List<OpeningsFlowWeekModel> Weeks { get; set; } = [];
}
