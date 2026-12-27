using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Job.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>One open job with the number of its openings that are open now.</summary>
public readonly record struct DemandJob(string? Specialty, string? Location, int OpenOpenings);

/// <summary>
/// The rules of the demand heat grid (Chunk 55d), pure so they are testable without a database.
///
/// <b>What is counted.</b> Open openings (approved, not closed) of jobs that are open. A job with no openings adds nothing. See <see cref="OpeningsFlowRules.IsOpen"/> for what "open" means for a reopened opening.
/// <b>Specialty (rows).</b> <c>Job.Specialty</c>, trimmed. Spellings that differ only by case are one row, named by the first spelling in ordinal order. A job with no specialty goes to the "No specialty" row (last).
/// <b>State (columns).</b> <see cref="JobLocationState.Parse"/> on <c>Job.Location</c>; a job it cannot place goes to the "Unknown state" column (last). A state is never guessed.
/// <b>Order.</b> Rows and columns: most open openings first, then by name; the Unknown column and the No-specialty row last.
/// </summary>
public static class DemandRules
{
    public const string GroupBySpecialtyAndState = "specialty,state";
    /// <summary>The row key of the "No specialty" row: a value no real specialty is expected to have, because <c>[Required]</c> keys cannot be empty.</summary>
    public const string NoSpecialtyKey = "~none~";
    public const string UnknownStateKey = "unknown";
    public const string UnknownStateName = "Unknown state";
    public const string NoSpecialtyName = "No specialty";

    /// <summary>
    /// Reads the <c>groupBy</c> query value. Empty means the default; otherwise it must name exactly "specialty" and "state" (either order, any case, spaces allowed). Other groupings are reserved and answered with a message
    /// (the controller turns it into a 422). Returns the canonical value, or null with the message.
    /// </summary>
    public static string? ParseGroupBy(string? groupBy, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(groupBy))
        {
            return GroupBySpecialtyAndState;
        }

        var parts = groupBy.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.ToLowerInvariant())
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();
        if (parts.Count == 2 && parts[0] == "specialty" && parts[1] == "state")
        {
            return GroupBySpecialtyAndState;
        }

        error = "groupBy must be \"specialty,state\"; no other grouping is available yet.";
        return null;
    }

    public static DemandReportModel Build(IEnumerable<DemandJob> jobs)
    {
        var placed = jobs
            .Where(x => x.OpenOpenings > 0)
            .Select(x => new
            {
                Specialty = string.IsNullOrWhiteSpace(x.Specialty) ? null : x.Specialty.Trim(),
                State = JobLocationState.Parse(x.Location),
                x.OpenOpenings,
            })
            .ToList();

        // One display spelling per case-insensitive specialty: the first in ordinal order, so the result never depends on row order.
        var spelling = placed
            .Where(x => x.Specialty != null)
            .GroupBy(x => x.Specialty!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Specialty!).Min(StringComparer.Ordinal)!, StringComparer.OrdinalIgnoreCase);

        var items = placed
            .Select(x => (RowKey: x.Specialty == null ? NoSpecialtyKey : spelling[x.Specialty], ColumnKey: x.State ?? UnknownStateKey, x.OpenOpenings))
            .ToList();

        var rows = items
            .GroupBy(x => x.RowKey, StringComparer.Ordinal)
            .Select(g => new DemandRowModel
            {
                Key = g.Key,
                Name = g.Key == NoSpecialtyKey ? NoSpecialtyName : g.Key,
                IsUnspecified = g.Key == NoSpecialtyKey,
                OpenOpenings = g.Sum(x => x.OpenOpenings),
                JobCount = g.Count(),
            })
            .OrderBy(x => x.IsUnspecified)
            .ThenByDescending(x => x.OpenOpenings)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Name, StringComparer.Ordinal)
            .ToList();

        var columns = items
            .GroupBy(x => x.ColumnKey, StringComparer.Ordinal)
            .Select(g => new DemandColumnModel
            {
                Key = g.Key,
                Name = g.Key == UnknownStateKey ? UnknownStateName : g.Key,
                IsUnknown = g.Key == UnknownStateKey,
                OpenOpenings = g.Sum(x => x.OpenOpenings),
                JobCount = g.Count(),
            })
            .OrderBy(x => x.IsUnknown)
            .ThenByDescending(x => x.OpenOpenings)
            .ThenBy(x => x.Name, StringComparer.Ordinal)
            .ToList();

        var rowOrder = rows.Select((x, i) => (x.Key, i)).ToDictionary(x => x.Key, x => x.i, StringComparer.Ordinal);
        var columnOrder = columns.Select((x, i) => (x.Key, i)).ToDictionary(x => x.Key, x => x.i, StringComparer.Ordinal);
        var cells = items
            .GroupBy(x => (x.RowKey, x.ColumnKey))
            .Select(g => new DemandCellModel { RowKey = g.Key.RowKey, ColumnKey = g.Key.ColumnKey, OpenOpenings = g.Sum(x => x.OpenOpenings), JobCount = g.Count() })
            .OrderBy(x => rowOrder[x.RowKey])
            .ThenBy(x => columnOrder[x.ColumnKey])
            .ToList();

        return new DemandReportModel
        {
            ReportType = ReportTypeConstants.Snapshot,
            GroupBy = GroupBySpecialtyAndState,
            OpenOpeningCount = items.Sum(x => x.OpenOpenings),
            OpenJobCount = items.Count,
            Rows = rows,
            Columns = columns,
            Cells = cells,
        };
    }
}
