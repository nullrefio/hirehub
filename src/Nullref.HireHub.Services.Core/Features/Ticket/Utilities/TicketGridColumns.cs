namespace Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

/// <summary>
/// The pipeline grid's column and sort vocabulary (Chunk 59a). One list, used by the grid query (sort), the saved view's stored grid state (columns, sort) and the Angular grid, so a stored view can never name a column the
/// grid does not have. Columns are plain keys; a custom field is <c>cf:{custom field id}</c>. The chooser can hide any column except <see cref="Candidate"/>.
/// </summary>
public static class TicketGridColumns
{
    public const string Candidate = "candidate";
    public const string Job = "job";
    public const string Client = "client";
    public const string Facility = "facility";
    public const string Stage = "stage";
    public const string DaysInStage = "daysInStage";
    public const string Due = "due";
    public const string Assignee = "assignee";
    public const string Readiness = "readiness";
    public const string Submittal = "submittal";
    public const string Availability = "availability";
    public const string LicenceStates = "licenceStates";
    public const string Blocked = "blocked";
    public const string LastActivity = "lastActivity";
    public const string Source = "source";

    public const string CustomFieldPrefix = "cf:";

    /// <summary>The built-in columns, in the order the chooser lists them.</summary>
    public static readonly IReadOnlyList<string> BuiltIn =
    [
        Candidate, Job, Client, Facility, Stage, DaysInStage, Due, Assignee, Readiness, Submittal, Availability, LicenceStates, Blocked, LastActivity, Source,
    ];

    /// <summary>What a view with no stored columns shows.</summary>
    public static readonly IReadOnlyList<string> Default = [Candidate, Job, Facility, Stage, DaysInStage, Assignee, Readiness, LastActivity];

    /// <summary>The columns the server can sort by (everything else is computed after the page is read).</summary>
    public static readonly IReadOnlyList<string> Sortable = [Candidate, Job, Client, Facility, Stage, DaysInStage, Due, Assignee, Blocked, LastActivity];

    /// <summary>Chunk 60a, "Due first": soonest stage due time first (late tickets lead), tickets with no clock last. The server works it out in memory (it is a date plus a per-stage number of days), see <c>TicketGridService</c>.</summary>
    public const string DueFirstOrder = Due;

    /// <summary>The default sort: longest in stage first.</summary>
    public const string DefaultOrder = DaysInStage + ":desc";

    /// <summary>Most columns a view may store (the built-in ones plus a generous number of custom fields).</summary>
    public const int MaxColumns = 40;

    public static bool IsKnown(string key)
        => BuiltIn.Contains(key, StringComparer.Ordinal) || TryCustomField(key, out _);

    public static bool TryCustomField(string key, out Guid fieldId)
    {
        fieldId = Guid.Empty;
        return key.StartsWith(CustomFieldPrefix, StringComparison.Ordinal) && Guid.TryParse(key[CustomFieldPrefix.Length..], out fieldId) && fieldId != Guid.Empty;
    }

    public static string CustomField(Guid fieldId) => CustomFieldPrefix + fieldId.ToString("D");

    /// <summary>Splits "{column}" / "{column}:desc" into the column and the direction. Null when the text is not a sortable column.</summary>
    public static (string Column, bool Descending)? ParseOrder(string? order)
    {
        if (string.IsNullOrWhiteSpace(order))
            return null;

        var text = order.Trim();
        var descending = false;
        var colon = text.IndexOf(':');
        if (colon >= 0)
        {
            var direction = text[(colon + 1)..];
            if (!direction.Equals("desc", StringComparison.OrdinalIgnoreCase) && !direction.Equals("asc", StringComparison.OrdinalIgnoreCase))
                return null;
            descending = direction.Equals("desc", StringComparison.OrdinalIgnoreCase);
            text = text[..colon];
        }

        var column = Sortable.FirstOrDefault(x => x.Equals(text, StringComparison.OrdinalIgnoreCase));
        return column == null ? null : (column, descending);
    }

    /// <summary>Checks a stored column list: known keys only, no repeats, <see cref="Candidate"/> present and first, at most <see cref="MaxColumns"/>. Returns the cleaned list, or null for "use the default" (an empty list). 422 <c>grid_columns_invalid</c>.</summary>
    public static List<string>? NormalizeColumns(IReadOnlyCollection<string>? columns)
    {
        if (columns == null || columns.Count == 0)
            return null;

        var cleaned = new List<string>();
        foreach (var raw in columns)
        {
            var key = raw?.Trim() ?? string.Empty;
            if (!IsKnown(key))
                throw new CodedUnprocessableException("grid_columns_invalid", $"'{key}' is not a grid column.");
            if (!cleaned.Contains(key, StringComparer.Ordinal))
                cleaned.Add(key);
        }

        if (cleaned.Count > MaxColumns)
            throw new CodedUnprocessableException("grid_columns_invalid", $"A grid can show at most {MaxColumns} columns.");

        cleaned.Remove(Candidate);
        cleaned.Insert(0, Candidate);
        return cleaned;
    }

    /// <summary>Checks a stored sort ("{column}" or "{column}:desc") and returns it in canonical form, or null for none. 422 <c>grid_sort_invalid</c>.</summary>
    public static string? NormalizeOrder(string? order)
    {
        if (string.IsNullOrWhiteSpace(order))
            return null;

        var parsed = ParseOrder(order) ?? throw new CodedUnprocessableException("grid_sort_invalid", "That is not a column the grid can sort by.");
        return parsed.Descending ? parsed.Column + ":desc" : parsed.Column;
    }
}
