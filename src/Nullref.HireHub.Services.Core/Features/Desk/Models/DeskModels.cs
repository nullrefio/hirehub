namespace Nullref.HireHub.Services.Core.Features.Desk.Models;

/// <summary>
/// <c>GET desk/me</c> (Chunk 55a, PLACEMENT-INSIGHTS-PLAN.md): the signed-in user's My Desk page in one answer. "What do I need to do today, and am I on track this week?" It is the caller's own
/// data (their jobs, tickets, interviews, messages), so it needs no permission beyond being signed in; the parts that read other people's records (credentials, assignments) are filled only when the caller
/// holds ViewCandidates, and are otherwise absent, which the page reads as "hide this tile".
///
/// Everything here is a count or a name: no rate, no percentage (small numbers make rates meaningless), nothing demographic. The one exception is the Weekly spread tile (Chunk 62a), money, only for a caller with ViewRates.
/// </summary>
public class DeskModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateTime GeneratedAt { get; set; }

    /// <summary>The caller's current local date (from the time zone the page sent; UTC when none or unknown).</summary>
    [Required]
    public DateOnly Today { get; set; }

    /// <summary>The Monday of the current week in that time zone. Weeks run Monday to Sunday.</summary>
    [Required]
    public DateOnly WeekStartsOn { get; set; }

    /// <summary>True for a user with neither ViewKanbanBoard nor MoveTicketStage tenant-wide (a hiring manager or interviewer): the stalled and unread lines are then not part of their desk.</summary>
    [Required]
    public bool IsHiringManagerMode { get; set; }

    /// <summary>Always four, in the order Submittals, Interviews, Offers, Starts.</summary>
    [Required]
    public List<DeskMetricModel> Metrics { get; set; } = [];

    /// <summary>The Expiring credentials tile. Null when the caller may not read candidates' credentials (ViewCandidates): the page hides the tile.</summary>
    public DeskCredentialsModel? Credentials { get; set; }

    /// <summary>Chunk 62a: the Weekly spread tile. Null unless the caller holds ViewRates tenant-wide (the only tile with money in it): the page hides the tile.</summary>
    public DeskSpreadModel? Spread { get; set; }

    /// <summary>Chunk 64a: the "GP booked, next 13 weeks" tile. Null unless the caller holds ViewRates tenant-wide (money): the page hides the tile.</summary>
    public DeskBookedGpModel? BookedGp { get; set; }

    /// <summary>Chunk 64b: the "starts not clear" tile, the caller's own scheduled starts in the next 14 days whose required credentials are not all ready. Null when the caller may not read candidates' credentials (ViewCandidates): the page hides the tile.</summary>
    public DeskClearToStartModel? ClearToStart { get; set; }

    /// <summary>The to-do list groups in display order (Stalled, ScorecardOwed, UnreadMessage, EndingSoon, AwaitingClient). A group is absent when its source is not for this caller (no stalled or unread lines for a
    /// hiring manager, no ending-soon or awaiting-client line without ViewCandidates); a present group may still be empty.</summary>
    [Required]
    public List<DeskTodoGroupModel> Todo { get; set; } = [];

    /// <summary>The totals of every group, with the unread conversations counted once each.</summary>
    [Required]
    public int TodoTotal { get; set; }
}

/// <summary>One of the four numbers: how many applications reached the point this week, and the last twelve weeks for the sparkline.</summary>
public class DeskMetricModel : AbstractValidatableModel, IModel
{
    [Required]
    public DeskMetricConstants Metric { get; set; }

    /// <summary>Applications whose first entry into the point fell in the current week so far.</summary>
    [Required]
    public int ThisWeek { get; set; }

    /// <summary>The whole of last week.</summary>
    [Required]
    public int LastWeek { get; set; }

    /// <summary>Last week up to the same weekday and time as now, the fair comparison for a week that is not over yet.</summary>
    [Required]
    public int LastWeekToDate { get; set; }

    /// <summary>This week so far against <see cref="LastWeekToDate"/>.</summary>
    [Required]
    public DeskTrendConstants Trend { get; set; }

    /// <summary>The last 12 weeks, oldest first; the last entry is the current (partial) week.</summary>
    [Required]
    public List<DeskWeekCountModel> Weeks { get; set; } = [];

    /// <summary>Chunk 62b: the weekly target in force today for the caller (their own, else the team default), or null when there is none, in which case the tile looks as it always did. Compare it with <see cref="ThisWeek"/>.</summary>
    public decimal? Target { get; set; }

    /// <summary>Chunk 62b: true when <see cref="Target"/> is the caller's own, false when it is the team default. Only meaningful with a target.</summary>
    public bool TargetIsPersonal { get; set; }
}

/// <summary>One week of a sparkline.</summary>
public class DeskWeekCountModel : AbstractValidatableModel, IModel
{
    /// <summary>The Monday the week starts on.</summary>
    [Required]
    public DateOnly StartsOn { get; set; }

    [Required]
    public int Count { get; set; }

    /// <summary>True for the last entry, the week that is still running.</summary>
    [Required]
    public bool IsCurrentWeek { get; set; }
}

/// <summary>The Expiring credentials tile: documents in the wallets of the clinicians the caller works with, from the credential expiry radar (Chunk 53b) narrowed to the caller's own candidates.</summary>
public class DeskCredentialsModel : AbstractValidatableModel, IModel
{
    /// <summary>How many credentials expire from today through <see cref="Days"/> days from now.</summary>
    [Required]
    public int ExpiringSoon { get; set; }

    /// <summary>How many already expired in the last 90 days and were not renewed.</summary>
    [Required]
    public int AlreadyExpired { get; set; }

    /// <summary>The look-ahead of <see cref="ExpiringSoon"/> (30).</summary>
    [Required]
    public int Days { get; set; }
}

/// <summary>The "starts not clear" tile (Chunk 64b): how many of the caller's own scheduled starts within <see cref="Days"/> days have required credentials that are not ready, and, with ViewRates, the GP of those assignments.</summary>
public class DeskClearToStartModel : AbstractValidatableModel, IModel
{
    /// <summary>The look-ahead (14).</summary>
    [Required]
    public int Days { get; set; }

    [Required]
    public int MyCount { get; set; }

    /// <summary>The GP of the whole assignments counted; null without ViewRates, or when none of them has usable rates.</summary>
    public decimal? MyGpAtRisk { get; set; }
}

/// <summary>
/// The Weekly spread tile (Chunk 62a): the margin (bill rate minus pay rate, times guaranteed hours for an hourly rate) the caller's own assignments earn across the current week, Monday to Sunday, at the rates in force on each day
/// (<c>SpreadRules</c>). A whole-week figure, not a "so far" one, so it reads as the weekly run-rate. Only for a caller with ViewRates; the team figures also need ViewAnalytics and at least the minimum sample of assignments.
/// </summary>
public class DeskSpreadModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateOnly WeekStartsOn { get; set; }

    [Required]
    public DateOnly WeekEndsOn { get; set; }

    /// <summary>The caller's assignments' spread across the week.</summary>
    [Required]
    public decimal MySpread { get; set; }

    /// <summary>Assignments that earn spread this week (N).</summary>
    [Required]
    public int MyAssignmentCount { get; set; }

    /// <summary>Of those, how many are in the Thin margin band (below the thin cut-off, see <see cref="ThinBelow"/>) today.</summary>
    [Required]
    public int MyThinCount { get; set; }

    /// <summary>Assignments running this week with no usable rates (none entered, or an hourly rate without guaranteed hours): they are not in the figure.</summary>
    [Required]
    public int MyAssignmentsWithoutRates { get; set; }

    /// <summary>The margin share below which a deal is thin, 0 to 1, so the page can say it without hard-coding it.</summary>
    [Required]
    public decimal ThinBelow { get; set; }

    /// <summary>Chunk 62b: the weekly spread target in force today for the caller (their own, else the team default), or null when there is none. Compare it with <see cref="MySpread"/>. This model exists only for a caller with ViewRates.</summary>
    public decimal? Target { get; set; }

    /// <summary>Chunk 62b: true when <see cref="Target"/> is the caller's own, false when it is the team default.</summary>
    public bool TargetIsPersonal { get; set; }

    /// <summary>The whole agency's spread for the week. Null without ViewAnalytics, and when fewer than the minimum sample of assignments earn it.</summary>
    public decimal? TeamSpread { get; set; }

    public int? TeamAssignmentCount { get; set; }

    public int? TeamThinCount { get; set; }
}

/// <summary>
/// The "GP booked, next 13 weeks" tile (Chunk 64a): the gross profit the caller's own assignments already have contracted across the current and next twelve Monday-to-Sunday weeks, and the upside if the ones ending in that time are extended
/// (<c>BookedGpRules</c>). Only for a caller with ViewRates; the team figures also need ViewAnalytics and at least the minimum sample of assignments.
/// </summary>
public class DeskBookedGpModel : AbstractValidatableModel, IModel
{
    /// <summary>The horizon in weeks (13).</summary>
    [Required]
    public int Weeks { get; set; }

    [Required]
    public decimal MyContracted { get; set; }

    /// <summary>What a four-week extension of each of the caller's assignments ending in the horizon would add.</summary>
    [Required]
    public decimal MyUpside { get; set; }

    /// <summary>Assignments of the caller with usable rates that run in the horizon (N).</summary>
    [Required]
    public int MyAssignmentCount { get; set; }

    /// <summary>Of those, how many end in the horizon and could be extended.</summary>
    [Required]
    public int MyEndingCount { get; set; }

    /// <summary>The whole agency's contracted GP. Null without ViewAnalytics, and when fewer than the minimum sample of assignments have rates.</summary>
    public decimal? TeamContracted { get; set; }

    public decimal? TeamUpside { get; set; }

    /// <summary>Null without a 12-month extension rate.</summary>
    public decimal? TeamExpected { get; set; }

    public decimal? ExtensionRate { get; set; }
}

/// <summary>One group of the to-do list: the real total and at most ten lines.</summary>
public class DeskTodoGroupModel : AbstractValidatableModel, IModel
{
    [Required]
    public DeskTodoKindConstants Kind { get; set; }

    [Required]
    public int Total { get; set; }

    [Required]
    public List<DeskTodoItemModel> Items { get; set; } = [];
}

/// <summary>One line of the to-do list. Which fields are filled depends on the group (see <see cref="DeskTodoKindConstants"/>); the page builds the sentence and the link from them. A stalled line carries the stage and
/// days, a scorecard line the time the interview ended, an unread line the count, an ending-soon line the last day. Never a rate, never anything demographic.</summary>
public class DeskTodoItemModel : AbstractValidatableModel, IModel
{
    /// <summary>The candidate's name (stalled, scorecard, ending soon) or the conversation subject (unread).</summary>
    [Required]
    public string Title { get; set; } = string.Empty;

    public Guid? TicketId { get; set; }

    public Guid? CandidateId { get; set; }

    public Guid? JobId { get; set; }

    public string? JobTitle { get; set; }

    public Guid? ConversationId { get; set; }

    public Guid? InterviewPanelId { get; set; }

    /// <summary>The assignment, for an ending-soon line (the ending-soon queue works on this id).</summary>
    public Guid? AssignmentId { get; set; }

    /// <summary>Stalled: the current stage.</summary>
    public string? StageName { get; set; }

    /// <summary>Awaiting client: the client contact the candidate was sent to (a business contact), when there was one.</summary>
    public string? ContactName { get; set; }

    /// <summary>Stalled: whole days in the stage. Ending soon: days left (0 on the last day). Awaiting client: whole days since it was sent.</summary>
    public int? Days { get; set; }

    /// <summary>Stalled: the stage's target days.</summary>
    public int? TargetDays { get; set; }

    /// <summary>Unread: how many unread messages the conversation has.</summary>
    public int? Count { get; set; }

    /// <summary>Scorecard: when the interview ended. Unread: when the newest message arrived. Awaiting client: when the submittal was sent.</summary>
    public DateTime? At { get; set; }

    /// <summary>Ending soon: the assignment's last day.</summary>
    public DateOnly? EndsOn { get; set; }
}
