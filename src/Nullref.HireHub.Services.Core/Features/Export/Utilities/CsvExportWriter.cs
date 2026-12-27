using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;

namespace Nullref.HireHub.Services.Core.Features.Export.Utilities;

/// <summary>
/// The one place a CSV download is written (Chunk 59c, AGENCY-WORKFLOW-PLAN.md): the grid, the candidates list, the submittals list and every analytics table all go through <see cref="Write"/>, so the rules below hold for all of them.
/// <list type="bullet">
/// <item><b>UTF-8 with a byte-order mark</b> (Excel opens non-ASCII names correctly), CRLF line ends, RFC 4180 quoting through CsvHelper (the importer's own library).</item>
/// <item><b>Formula injection.</b> A text cell whose first character (after any leading spaces) is <c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, a tab or a carriage return gets a single quote put in front of it, so a spreadsheet shows it as text instead of running it
/// (<see cref="Sanitize"/>). Headers go through the same rule (custom field names are typed by an administrator). Numbers, dates and booleans are written from their typed value, never from text, so a negative number stays a number.
/// <see cref="Unsanitize"/> undoes the quote for the candidate importer, so an exported phone number such as <c>+1 555 0100</c> imports back unchanged.</item>
/// <item><b>A size cap</b> (<see cref="MaxRows"/>): a bigger result is a 422 <c>export_too_large</c> asking the caller to narrow the filter, never a silently cut file.</item>
/// </list>
/// Pure and static, so it is testable without a database. Cell types: string, bool ("Yes" / "No"), int / long / decimal / double (invariant culture), <see cref="DateOnly"/> (<c>yyyy-MM-dd</c>), <see cref="DateTime"/> (<c>yyyy-MM-dd HH:mm</c>, UTC), enums (their display name),
/// null (empty). An enum is written as its display name.
/// </summary>
public static class CsvExportWriter
{
    /// <summary>The most data rows one export holds.</summary>
    public const int MaxRows = 50_000;

    public const string ContentType = "text/csv; charset=utf-8";

    /// <summary>The characters that make a spreadsheet treat a cell as a formula.</summary>
    private static readonly char[] FormulaStarts = ['=', '+', '-', '@', '\t', '\r'];

    /// <summary><c>candidates-2026-10-09.csv</c>: the base name and the UTC date of the export.</summary>
    public static string FileName(string baseName, DateTime nowUtc) => $"{baseName}-{nowUtc:yyyy-MM-dd}.csv";

    /// <summary>True when a spreadsheet would run the text as a formula: its first character, after any leading spaces and single quotes, is one of <see cref="FormulaStarts"/>. (Quotes are skipped so that the text <c>'=x</c> is guarded too, which keeps
    /// <see cref="Sanitize"/> and <see cref="Unsanitize"/> exact inverses.)</summary>
    private static bool IsDangerous(string text)
    {
        var first = text.TrimStart(' ', '\'');
        return first.Length > 0 && Array.IndexOf(FormulaStarts, first[0]) >= 0;
    }

    /// <summary>Puts a single quote in front of a text that a spreadsheet would run as a formula. Anything else comes back unchanged.</summary>
    public static string Sanitize(string? text)
        => string.IsNullOrEmpty(text) ? string.Empty : IsDangerous(text) ? "'" + text : text;

    /// <summary>The reverse of <see cref="Sanitize"/> for a cell read back from a file (<c>Unsanitize(Sanitize(x)) == x</c> for every text): a leading single quote that sits in front of a text a spreadsheet would run is dropped; any other text is kept as it is.</summary>
    public static string Unsanitize(string? text)
        => !string.IsNullOrEmpty(text) && text[0] == '\'' && IsDangerous(text[1..]) ? text[1..] : text ?? string.Empty;

    /// <summary>The text of one cell (see the class comment for the types). Strings are sanitised here.</summary>
    public static string FormatCell(object? value) => value switch
    {
        null => string.Empty,
        string text => Sanitize(text),
        bool flag => flag ? "Yes" : "No",
        DateOnly day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTime moment => moment.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        int number => number.ToString(CultureInfo.InvariantCulture),
        long number => number.ToString(CultureInfo.InvariantCulture),
        decimal number => number.ToString("0.####", CultureInfo.InvariantCulture),
        double number => number.ToString("0.####", CultureInfo.InvariantCulture),
        Enum choice => EnumLabel(choice),
        IFormattable other => other.ToString(null, CultureInfo.InvariantCulture),
        _ => Sanitize(value.ToString()),
    };

    /// <summary>An enum value as the label people see: its <c>[Display(Name)]</c>, else its name.</summary>
    public static string EnumLabel(Enum value)
    {
        var name = value.ToString();
        var member = value.GetType().GetField(name);
        return member?.GetCustomAttributes(typeof(DisplayAttribute), false).FirstOrDefault() is DisplayAttribute { Name: { Length: > 0 } label } ? label : name;
    }

    /// <summary>A rate held as a 0 to 1 fraction, as a percentage with one decimal; null stays null (withheld or not applicable).</summary>
    public static decimal? Percent(decimal? fraction) => fraction is { } value ? Math.Round(value * 100m, 1) : null;

    /// <summary>The file: a header row and the data rows, UTF-8 with a BOM. More than <see cref="MaxRows"/> rows is a 422 <c>export_too_large</c>.</summary>
    public static byte[] Write(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<object?>> rows)
    {
        using var stream = new MemoryStream();
        using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true))
        using (var csv = new CsvWriter(writer, new CsvConfiguration(CultureInfo.InvariantCulture) { NewLine = "\r\n" }))
        {
            foreach (var header in headers)
                csv.WriteField(Sanitize(header));
            csv.NextRecord();

            var count = 0;
            foreach (var row in rows)
            {
                if (++count > MaxRows)
                    throw new CodedUnprocessableException("export_too_large", $"This export has more than {MaxRows:N0} rows. Narrow the filter or the date range and try again.");

                for (var i = 0; i < headers.Count; i++)
                    csv.WriteField(FormatCell(i < row.Count ? row[i] : null));
                csv.NextRecord();
            }
        }

        return stream.ToArray();
    }
}
