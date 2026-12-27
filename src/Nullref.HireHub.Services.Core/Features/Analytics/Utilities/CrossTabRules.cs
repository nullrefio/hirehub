using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Job.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>One side of a cross-tab for one ticket: a stable key, the name to show and whether it is a catch-all ("No specialty", "Unknown state").</summary>
public readonly record struct CrossTabValue(string Key, string Name, bool IsCatchAll);

/// <summary>One ticket's place in the cross-tab: its value on the row dimension and on the column dimension.</summary>
public readonly record struct CrossTabTicket(CrossTabValue Row, CrossTabValue Column);

/// <summary>
/// The rules of the cross-tab (Chunk 63a), pure so they are testable without a database.
///
/// <b>Dimensions.</b> specialty (<c>Job.Specialty</c>), state (<see cref="JobLocationState.Parse"/> on <c>Job.Location</c>), facility (the job's facility record, else its facility text), client (the facility's client),
/// recruiter (the ticket's assignee, else the job's recruiter, as they are now), stage (the ticket's stage now, by name) and source (<see cref="SourceYieldRules.SourceName"/>). Two different dimensions; the same twice is a 422.
/// <b>Spelling.</b> Values that differ only by case are one row; the shown spelling is the first in ordinal order, so the result never depends on row order.
/// <b>Order.</b> Biggest total first, then by name; "Other" and then the catch-all ("No specialty", "Unknown state", "No facility", "No client", "Unassigned") last.
/// <b>Too many.</b> At most <see cref="MaxHeaders"/> named rows (or columns) are listed; the smaller ones are folded into one "Other (n more)" value, so a cross-tab of a hundred facilities stays a table a person can read.
/// <b>Small N (Decision 6).</b> A cell with 1 to (minimum - 1) tickets is withheld (<c>IsSuppressed</c>, no count); a row or column total under the minimum is withheld too; a report with fewer tickets than the minimum in all
/// is reduced to its N. Zero cells are not listed. Withholding a cell while the totals around it are printed can let a reader subtract a single withheld cell out of its row total; the page says so. It is the same trade-off the other cohort reports make.
/// </summary>
public static class CrossTabRules
{
    public const int MaxRangeDays = SourceYieldRules.MaxRangeDays;
    public const int MaxHeaders = 25;

    public const string Specialty = "specialty";
    public const string State = "state";
    public const string Facility = "facility";
    public const string Client = "client";
    public const string Recruiter = "recruiter";
    public const string Stage = "stage";
    public const string Source = "source";
    public const string DefaultGroupBy = "specialty,state";

    public const string NoneKey = "~none~";
    public const string OtherKey = "~other~";

    /// <summary>Every dimension, in the order the page offers them.</summary>
    public static readonly IReadOnlyList<(string Key, string Name)> Dimensions =
    [
        (Specialty, "Specialty"), (State, "State"), (Facility, "Facility"), (Client, "Client"), (Recruiter, "Recruiter"), (Stage, "Stage"), (Source, "Source"),
    ];

    public static string NameOf(string dimension) => Dimensions.FirstOrDefault(x => x.Key == dimension).Name ?? dimension;

    /// <summary>
    /// Reads the <c>groupBy</c> query value: "row,column" (for example "recruiter,stage"). Empty means "specialty,state". Both parts must be known dimensions and different. Returns false with a message otherwise (the controller
    /// turns it into a 422).
    /// </summary>
    public static bool TryParseGroupBy(string? groupBy, out string rowDimension, out string columnDimension, out string? error)
    {
        rowDimension = string.Empty;
        columnDimension = string.Empty;
        error = null;
        var parts = (string.IsNullOrWhiteSpace(groupBy) ? DefaultGroupBy : groupBy)
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.ToLowerInvariant())
            .ToList();
        var known = Dimensions.Select(x => x.Key).ToHashSet();
        if (parts.Count != 2 || !parts.All(known.Contains))
        {
            error = $"groupBy must name two of {string.Join(", ", Dimensions.Select(x => x.Key))}, rows first, for example \"{DefaultGroupBy}\".";
            return false;
        }

        if (parts[0] == parts[1])
        {
            error = "groupBy must name two different dimensions.";
            return false;
        }

        rowDimension = parts[0];
        columnDimension = parts[1];
        return true;
    }

    // ------------------------------------------------------------------------------------------- values of one ticket

    private static CrossTabValue Text(string? text, string noneName)
        => string.IsNullOrWhiteSpace(text) ? new CrossTabValue(NoneKey, noneName, true) : new CrossTabValue(text.Trim().ToLowerInvariant(), text.Trim(), false);

    public static CrossTabValue SpecialtyValue(string? specialty) => Text(specialty, "No specialty");

    public static CrossTabValue StateValue(string? location)
        => JobLocationState.Parse(location) is { } code ? new CrossTabValue(code, code, false) : new CrossTabValue(NoneKey, "Unknown state", true);

    /// <summary>The facility record when the job has one (two facilities with the same name stay apart), else the free-text facility, else "No facility".</summary>
    public static CrossTabValue FacilityValue(Guid? facilityId, string? facilityName, string? facilityText)
        => facilityId is { } id && !string.IsNullOrWhiteSpace(facilityName) ? new CrossTabValue("id:" + id.ToString("N"), facilityName.Trim(), false) : Text(facilityText, "No facility");

    public static CrossTabValue ClientValue(Guid? clientId, string? clientName)
        => clientId is { } id && !string.IsNullOrWhiteSpace(clientName) ? new CrossTabValue("id:" + id.ToString("N"), clientName.Trim(), false) : new CrossTabValue(NoneKey, "No client", true);

    public static CrossTabValue RecruiterValue(Guid? userId, string? name)
        => userId is { } id ? new CrossTabValue("id:" + id.ToString("N"), string.IsNullOrWhiteSpace(name) ? "Unknown user" : name.Trim(), false) : new CrossTabValue(NoneKey, "Unassigned", true);

    public static CrossTabValue StageValue(string? stageName) => Text(stageName, "No stage");

    public static CrossTabValue SourceValue(Guid? integrationClientId, string? integrationClientName, string? ticketSource)
    {
        var name = SourceYieldRules.SourceName(integrationClientName, ticketSource);
        return new CrossTabValue(SourceYieldRules.SourceKey(integrationClientId, name), name, false);
    }

    // ------------------------------------------------------------------------------------------- the table

    public static CrossTabReportModel Build(IReadOnlyList<CrossTabTicket> tickets, string rowDimension, string columnDimension, DateOnly from, DateOnly to, int minimum)
    {
        var report = new CrossTabReportModel
        {
            ReportType = ReportTypeConstants.Cohort,
            From = from,
            To = to,
            RowDimension = rowDimension,
            ColumnDimension = columnDimension,
            Dimensions = Dimensions.Select(x => new CrossTabDimensionModel { Key = x.Key, Name = x.Name }).ToList(),
            TicketCount = tickets.Count,
            MinimumSampleSize = minimum,
            MaxHeaders = MaxHeaders,
        };

        if (tickets.Count < minimum)
        {
            report.IsSuppressed = true;
            return report;
        }

        var rowOrder = Order(tickets.Select(x => x.Row).ToList());
        var columnOrder = Order(tickets.Select(x => x.Column).ToList());
        var cells = tickets
            .GroupBy(x => (Row: rowOrder.Fold(x.Row.Key), Column: columnOrder.Fold(x.Column.Key)))
            .Select(g => (g.Key.Row, g.Key.Column, Count: g.Count()))
            .ToList();

        report.Rows = rowOrder.Headers.Select(h => Header(h, cells.Where(c => c.Row == h.Key).Sum(c => c.Count), minimum)).ToList();
        report.Columns = columnOrder.Headers.Select(h => Header(h, cells.Where(c => c.Column == h.Key).Sum(c => c.Count), minimum)).ToList();

        foreach (var (row, column, count) in cells)
        {
            var withheld = count < minimum;
            report.Cells.Add(new CrossTabCellModel { RowKey = row, ColumnKey = column, IsSuppressed = withheld, Count = withheld ? null : count });
        }

        report.WithheldCellCount = report.Cells.Count(x => x.IsSuppressed);
        return report;
    }

    private static CrossTabHeaderModel Header(CrossTabValue value, int total, int minimum)
    {
        var withheld = total < minimum;
        return new CrossTabHeaderModel { Key = value.Key, Name = value.Name, IsCatchAll = value.IsCatchAll, IsSuppressed = withheld, Total = withheld ? null : total };
    }

    /// <summary>The ordered, capped headers of one side and the fold that maps a ticket's key to the header it lands in.</summary>
    private sealed class SideOrder(List<CrossTabValue> headers, HashSet<string> folded)
    {
        public List<CrossTabValue> Headers { get; } = headers;

        public string Fold(string key) => folded.Contains(key) ? OtherKey : key;
    }

    private static SideOrder Order(IReadOnlyList<CrossTabValue> values)
    {
        // One spelling per key: the first in ordinal order.
        var groups = values
            .GroupBy(x => x.Key, StringComparer.Ordinal)
            .Select(g => (Value: g.OrderBy(x => x.Name, StringComparer.Ordinal).First(), Count: g.Count()))
            .ToList();

        var named = groups.Where(x => !x.Value.IsCatchAll)
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.Value.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Value.Key, StringComparer.Ordinal)
            .ToList();
        var catchAll = groups.Where(x => x.Value.IsCatchAll).Select(x => x.Value).ToList();

        var headers = new List<CrossTabValue>();
        var folded = new HashSet<string>(StringComparer.Ordinal);
        if (named.Count > MaxHeaders)
        {
            headers.AddRange(named.Take(MaxHeaders - 1).Select(x => x.Value));
            var rest = named.Skip(MaxHeaders - 1).ToList();
            foreach (var item in rest)
            {
                folded.Add(item.Value.Key);
            }

            headers.Add(new CrossTabValue(OtherKey, $"Other ({rest.Count} more)", true));
        }
        else
        {
            headers.AddRange(named.Select(x => x.Value));
        }

        headers.AddRange(catchAll);
        return new SideOrder(headers, folded);
    }
}
