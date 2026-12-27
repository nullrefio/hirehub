using System.Globalization;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Export.Utilities;

/// <summary>A custom field the grid can show as a column.</summary>
public sealed record GridCustomField(Guid Id, string Name, CustomFieldTypeConstants Type);

/// <summary>
/// Chunk 59c: the pipeline grid as CSV. Pure: grid rows and the chosen column keys in, one <see cref="CsvTable"/> out. The rows come from <c>TicketGridService.List</c>, which has already applied the board's visibility, confidential-job and
/// confidential-field rules and left out what the caller may not see, so nothing here widens access; <see cref="ResolveColumns"/> additionally drops the columns the caller cannot see at all (licence states and availability without ViewCandidates, a
/// confidential custom field without ViewConfidentialFields) instead of writing an empty column. The grid carries no rates, so there are no rate columns.
/// </summary>
public static class TicketGridCsv
{
    public const string FileBase = "pipeline-grid";

    /// <summary>The columns to write, in order: the requested keys (comma separated; an unknown key, a custom field that does not exist or one the caller may not see is skipped), blank meaning the grid's default columns; the candidate column is always first;
    /// no repeats; at most <see cref="TicketGridColumns.MaxColumns"/>.</summary>
    public static List<string> ResolveColumns(string? requested, IReadOnlyCollection<GridCustomField> visibleCustomFields, bool canViewCandidates)
    {
        var keys = string.IsNullOrWhiteSpace(requested)
            ? TicketGridColumns.Default.ToList()
            : requested.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();

        var known = visibleCustomFields.Select(x => x.Id).ToHashSet();
        var result = new List<string> { TicketGridColumns.Candidate };
        foreach (var key in keys)
        {
            if (result.Contains(key, StringComparer.Ordinal))
                continue;
            if (TicketGridColumns.TryCustomField(key, out var fieldId))
            {
                if (!known.Contains(fieldId))
                    continue;
            }
            else if (!TicketGridColumns.BuiltIn.Contains(key, StringComparer.Ordinal))
            {
                continue;
            }

            if (!canViewCandidates && (key == TicketGridColumns.Availability || key == TicketGridColumns.LicenceStates))
                continue;

            result.Add(key);
            if (result.Count >= TicketGridColumns.MaxColumns)
                break;
        }

        return result;
    }

    public static CsvTable Build(IReadOnlyList<TicketGridRowModel> rows, IReadOnlyList<string> columns, IReadOnlyCollection<GridCustomField> customFields, DateTime nowUtc)
    {
        var fields = customFields.ToDictionary(x => x.Id);
        var headers = columns.Select(key => Header(key, fields)).ToList();
        var table = rows
            .Select(row => (IReadOnlyList<object?>)columns.Select(key => Cell(row, key, fields, nowUtc)).ToList())
            .ToList();
        return new CsvTable(FileBase, headers, table);
    }

    private static string Header(string key, Dictionary<Guid, GridCustomField> fields)
    {
        if (TicketGridColumns.TryCustomField(key, out var id))
            return fields.TryGetValue(id, out var field) ? field.Name : key;

        return key switch
        {
            TicketGridColumns.Candidate => "Candidate",
            TicketGridColumns.Job => "Job",
            TicketGridColumns.Client => "Client",
            TicketGridColumns.Facility => "Facility",
            TicketGridColumns.Stage => "Stage",
            TicketGridColumns.DaysInStage => "Days in stage",
            TicketGridColumns.Due => "Due (UTC)",
            TicketGridColumns.Assignee => "Assignee",
            TicketGridColumns.Readiness => "Credentials",
            TicketGridColumns.Submittal => "Latest submittal",
            TicketGridColumns.Availability => "Available from",
            TicketGridColumns.LicenceStates => "Licensed in",
            TicketGridColumns.Blocked => "Blocked reason",
            TicketGridColumns.LastActivity => "Last activity (UTC)",
            TicketGridColumns.Source => "Source",
            _ => key,
        };
    }

    private static object? Cell(TicketGridRowModel row, string key, Dictionary<Guid, GridCustomField> fields, DateTime nowUtc)
    {
        if (TicketGridColumns.TryCustomField(key, out var id))
        {
            row.CustomFieldValues.TryGetValue(id, out var raw);
            return fields.TryGetValue(id, out var field) ? CustomFieldCell(field.Type, raw) : raw;
        }

        return key switch
        {
            TicketGridColumns.Candidate => row.CandidateName,
            TicketGridColumns.Job => row.JobTitle,
            TicketGridColumns.Client => row.ClientName,
            TicketGridColumns.Facility => row.FacilityName,
            TicketGridColumns.Stage => row.StageName,
            TicketGridColumns.DaysInStage => row.Signals?.DaysInStage ?? Math.Max(0, (int)Math.Floor((nowUtc - row.CurrentStageEnteredAt).TotalDays)),
            TicketGridColumns.Due => row.Signals?.DueAt,
            TicketGridColumns.Assignee => row.AssignedToName,
            TicketGridColumns.Readiness => row.Signals?.Readiness is { Required: > 0 } readiness ? $"{readiness.Satisfied} of {readiness.Required}" : null,
            TicketGridColumns.Submittal => SubmittalText(row),
            TicketGridColumns.Availability => row.AvailableFrom,
            TicketGridColumns.LicenceStates => row.LicenceStates.Count == 0 ? null : string.Join(", ", row.LicenceStates),
            TicketGridColumns.Blocked => row.BlockedReason,
            TicketGridColumns.LastActivity => row.LastActivityAt,
            TicketGridColumns.Source => row.IntegrationClientName ?? row.Source,
            _ => null,
        };
    }

    /// <summary>"Interview requested 2026-10-01 (Dana Reyes)": the status, the day it was sent and the contact, when there is one.</summary>
    private static string? SubmittalText(TicketGridRowModel row)
    {
        if (row.Signals?.LatestSubmittal is not { } submittal)
            return null;

        var text = $"{CsvExportWriter.EnumLabel(submittal.Status)} {submittal.SubmittedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
        return string.IsNullOrWhiteSpace(submittal.ContactName) ? text : $"{text} ({submittal.ContactName})";
    }

    /// <summary>A number field is written as a number (so a negative value stays one), a date as <c>yyyy-MM-dd</c>, a date and time as <c>yyyy-MM-dd HH:mm</c>; text stays text. A value that does not parse is written as it is.</summary>
    private static object? CustomFieldCell(CustomFieldTypeConstants type, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        switch (type)
        {
            case CustomFieldTypeConstants.Numeric when decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var number):
                return number;
            case CustomFieldTypeConstants.Date when DateOnly.TryParse(raw, CultureInfo.InvariantCulture, out var day):
                return day;
            case CustomFieldTypeConstants.DateTime when DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var moment):
                return moment;
            default:
                return raw;
        }
    }
}
