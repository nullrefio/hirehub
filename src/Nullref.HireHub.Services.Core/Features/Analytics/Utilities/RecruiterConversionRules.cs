using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Desk.Utilities;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>One effective-dated row of a job's recruiter history, reduced to what attribution needs.</summary>
public readonly record struct RecruiterSpan(Guid? RecruiterUserId, DateTime ValidFrom, DateTime? ValidTo);

/// <summary>An application that first reached a step: which step, when, and who is on record for it (the inputs of <see cref="RecruiterConversionRules.Attribute"/>).</summary>
public readonly record struct StepEntry(DeskMetricConstants Step, DateTime At, Guid? RecruiterUserId);

/// <summary>
/// The rules of the recruiter conversion leaderboard (Chunk 55b), pure so they are testable without a database.
///
/// <b>The steps</b> are My Desk's four numbers with My Desk's milestone mapping (<see cref="DeskRules.StepReached"/>: Submittals is the first entry into a Submitted-to-client stage when the application's pipeline has one (Chunk 58a), otherwise the first entry into any stage past screening, the old approximation; Starts is the
/// day the Hired stage recorded the placement). <b>First entry only:</b> per application and step, only the earliest non-skipped transition into a mapped milestone counts, so back-and-forth moves never count twice. The first entry is
/// taken over all history and kept only if it falls inside the range, so an application that reached Interview last year and came back is not a new interview this month.
///
/// <b>Attribution (documented rule).</b> A step is credited to the recruiter on the application's job <i>at the moment of that transition</i>, read from the job's effective-dated <c>JobRecruiterHistory</c> (a row covers the
/// moment when <c>ValidFrom &lt;= at &lt; ValidTo</c>, or ValidTo is open). Each step is attributed on its own, so an application submitted under one recruiter and interviewed after a hand-over credits the submittal to the first and the
/// interview to the second. Fallbacks, in order, when the history has no covering row or the covering row has no recruiter: (1) the ticket's current assignee (<c>Ticket.AssignedToUserId</c>; tickets keep no assignment history, so this is
/// the best available answer), (2) the job's current recruiter (<c>Job.RecruiterUserId</c>, for a job whose history was never written), (3) nobody: the Unassigned row.
///
/// <b>Small-N.</b> A recruiter with fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> submittals shows that N only: no per-step counts, placements or ratio.
/// </summary>
public static class RecruiterConversionRules
{
    /// <summary>Longest range a request may ask for (a year, like the job-board yield).</summary>
    public const int MaxRangeDays = 366;

    /// <summary>The recruiter credited for a moment on a job. Pure; see the class remarks for the order.</summary>
    public static Guid? Attribute(DateTime at, IReadOnlyCollection<RecruiterSpan> jobHistory, Guid? ticketAssigneeUserId, Guid? jobCurrentRecruiterUserId)
    {
        // A history is built so at most one row is open and rows do not overlap; if data is odd, the latest-starting covering row wins.
        var covering = jobHistory
            .Where(x => x.ValidFrom <= at && (x.ValidTo == null || at < x.ValidTo))
            .OrderByDescending(x => x.ValidFrom)
            .FirstOrDefault();

        if (covering.RecruiterUserId is { } recruiter)
            return recruiter;

        return ticketAssigneeUserId ?? jobCurrentRecruiterUserId;
    }

    /// <summary>Builds the leaderboard rows from the attributed entries. <paramref name="names"/> maps a recruiter to the name shown; an unknown id falls back to "Unknown user".</summary>
    public static List<RecruiterConversionRowModel> Summarise(IEnumerable<StepEntry> entries, IReadOnlyDictionary<Guid, string> names)
    {
        var steps = DeskRules.Metrics;
        var rows = new List<(RecruiterConversionRowModel Row, int[] Counts)>();

        foreach (var group in entries.GroupBy(x => x.RecruiterUserId))
        {
            var counts = steps.Select(step => group.Count(x => x.Step == step)).ToArray();
            var submittals = counts[0];
            var suppressed = submittals < AnalyticsSuppressionHelper.MinimumSampleSize;
            var row = new RecruiterConversionRowModel
            {
                RecruiterUserId = group.Key,
                IsUnassigned = group.Key == null,
                Name = group.Key is { } id ? (names.TryGetValue(id, out var name) ? name : "Unknown user") : "Unassigned",
                SubmittalCount = submittals,
                IsSuppressed = suppressed,
            };

            if (!suppressed)
            {
                row.StepCounts = counts.ToList();
                row.PlacementCount = counts[3];
                row.SubmitToInterviewRatio = AnalyticsSuppressionHelper.SuppressRate(submittals, Ratio(counts[1], submittals));
            }

            rows.Add((row, counts));
        }

        // Unassigned last; then rows with numbers by placements, offers, interviews, submittals; suppressed rows (numbers withheld) after them, by N.
        return rows
            .OrderBy(x => x.Row.IsUnassigned)
            .ThenBy(x => x.Row.IsSuppressed)
            .ThenByDescending(x => x.Row.IsSuppressed ? 0 : x.Counts[3])
            .ThenByDescending(x => x.Row.IsSuppressed ? 0 : x.Counts[2])
            .ThenByDescending(x => x.Row.IsSuppressed ? 0 : x.Counts[1])
            .ThenByDescending(x => x.Counts[0])
            .ThenBy(x => x.Row.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Row)
            .ToList();
    }

    /// <summary>
    /// Chunk 62b: attaches progress against the weekly targets to each recruiter row (not to Unassigned, who has no person to hold to a target). The target of a step over the range comes from
    /// <see cref="RecruiterTargetRules.TargetBook.ForRange"/>; a suppressed row keeps its target but not its result (the small-N rule hides the count, and a percentage would give it away). Returns whether any row got a target.
    /// </summary>
    public static bool AttachTargets(IEnumerable<RecruiterConversionRowModel> rows, RecruiterTargetRules.TargetBook book, DateOnly from, DateOnly to)
    {
        var any = false;
        if (book.IsEmpty)
            return false;

        foreach (var row in rows.Where(x => !x.IsUnassigned))
        {
            for (var i = 0; i < DeskRules.Metrics.Length; i++)
            {
                var step = DeskRules.Metrics[i];
                var metric = RecruiterTargetRules.FromDeskMetric(step);
                if (book.ForRange(row.RecruiterUserId, metric, from, to) is not { } target)
                    continue;

                var perWeek = book.Resolve(row.RecruiterUserId, metric, to)?.PerWeek ?? 0m;
                var actual = row.IsSuppressed ? (int?)null : row.StepCounts.ElementAtOrDefault(i);
                row.Targets.Add(new RecruiterTargetProgressModel
                {
                    Metric = step,
                    PerWeek = perWeek,
                    Target = target.Target,
                    IsPersonal = target.IsPersonal,
                    Actual = actual,
                    PercentOfTarget = actual is { } a ? RecruiterTargetRules.PercentOfTarget(a, target.Target) : null,
                });
                any = true;
            }
        }

        return any;
    }

    /// <summary>
    /// Chunk 65a: attaches speed to submit to the rows. Each entry is a sample (<see cref="SpeedToSubmitRules"/>) with the recruiter credited at the moment of its first submittal (<see cref="Attribute"/>); only samples that have a submittal count. A row keeps its N always, but the
    /// median only when the row is not suppressed and N reaches the minimum sample size. A recruiter with samples but no row gets no new row. Returns the team median over all entries (null under the minimum).
    /// </summary>
    public static decimal? AttachSpeed(IEnumerable<RecruiterConversionRowModel> rows, IEnumerable<(Guid? RecruiterUserId, SpeedSample Sample)> entries)
    {
        var answered = entries.Where(x => x.Sample.FirstSubmittedAt != null).ToList();
        var byRecruiter = answered.GroupBy(x => x.RecruiterUserId).ToDictionary(g => g.Key ?? Guid.Empty, g => g.Select(x => x.Sample).ToList());
        foreach (var row in rows)
        {
            if (!byRecruiter.TryGetValue(row.RecruiterUserId ?? Guid.Empty, out var samples))
                continue;

            var (median, count, _) = SpeedToSubmitRules.Summarise(samples);
            row.SpeedToSubmitCount = count;
            row.SpeedToSubmitDays = row.IsSuppressed || median is not { } m ? null : (decimal)m;
        }

        return SpeedToSubmitRules.Summarise(answered.Select(x => x.Sample)).MedianDays is { } team ? (decimal)team : null;
    }

    /// <summary>Interviews over submittals as a 0 to 1 decimal rounded to three places; null when there are no submittals.</summary>
    public static decimal? Ratio(int part, int whole) => whole <= 0 ? null : Math.Round((decimal)part / whole, 3);

    public static string Description(DeskMetricConstants step) => step switch
    {
        DeskMetricConstants.Submittals => "First entry into a Submitted-to-client stage; for a pipeline without one, the first stage past screening (assessment, interview, onsite, offer or hired).",
        DeskMetricConstants.Interviews => "First entry into an interview or onsite stage.",
        DeskMetricConstants.Offers => "First entry into an offer stage.",
        DeskMetricConstants.Starts => "First entry into a hired stage: the day the placement was recorded.",
        _ => string.Empty,
    };
}
