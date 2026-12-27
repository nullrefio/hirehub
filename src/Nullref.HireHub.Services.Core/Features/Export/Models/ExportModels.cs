using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;
using Nullref.HireHub.Services.Core.Features.Export.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Features.Export.Models;

/// <summary>A finished CSV download (Chunk 59c). Not a wire model: the controller turns it into a <c>text/csv</c> file response.</summary>
public class CsvFileModel
{
    public byte[] Content { get; set; } = [];

    public string FileName { get; set; } = string.Empty;

    public string ContentType { get; set; } = CsvExportWriter.ContentType;

    /// <summary>Data rows, not counting the header.</summary>
    public int RowCount { get; set; }
}

/// <summary>The grid's filters (paging is ignored: an export is every row) plus the columns to write.</summary>
public class TicketGridExportQueryModel : TicketGridQueryModel
{
    /// <summary>Comma separated grid column keys (<c>candidate</c>, <c>stage</c>, <c>cf:&lt;custom field id&gt;</c>, ...) in the order to write them. Blank means the grid's default columns. An unknown key is ignored; the candidate
    /// column is always first.</summary>
    public string? Columns { get; set; }
}

/// <summary>Which analytics table to export and the same filters the report itself takes (a filter the report does not use is ignored).</summary>
public class AnalyticsExportQueryModel : IValidatableObject
{
    /// <summary>One of <see cref="AnalyticsReportTables.Keys"/>.</summary>
    public string? Report { get; set; }

    public Guid? JobId { get; set; }

    public Guid? StageId { get; set; }

    /// <summary>Chunk 65a: the client of the <c>client-scorecard</c> report.</summary>
    public Guid? ClientId { get; set; }

    /// <summary>First day / moment of the range; the day-based reports read the calendar day.</summary>
    public DateTime? From { get; set; }

    public DateTime? To { get; set; }

    public string? Specialty { get; set; }

    public string? GroupBy { get; set; }

    /// <summary>Chunk 64a: the horizon of the booked-GP report in weeks (1 to 26, default 13).</summary>
    public int? Weeks { get; set; }

    /// <summary>Chunk 66a: the horizon of the supply-vs-demand report in days (1 to 180, default 30).</summary>
    public int? HorizonDays { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var key = Report?.Trim();
        if (string.IsNullOrEmpty(key) || !AnalyticsReportTables.Keys.Contains(key, StringComparer.OrdinalIgnoreCase))
        {
            yield return new ValidationResult($"Report must be one of: {string.Join(", ", AnalyticsReportTables.Keys)}.", [nameof(Report)]);
            yield break;
        }

        if (Weeks is { } weeks && (weeks < 1 || weeks > BookedGpRules.MaxWeeks))
            yield return new ValidationResult($"Weeks must be between 1 and {BookedGpRules.MaxWeeks}.", [nameof(Weeks)]);
        if (HorizonDays is { } horizon && (horizon < BenchRules.MinHorizonDays || horizon > BenchRules.MaxHorizonDays))
            yield return new ValidationResult($"HorizonDays must be between {BenchRules.MinHorizonDays} and {BenchRules.MaxHorizonDays}.", [nameof(HorizonDays)]);
        if (AnalyticsReportTables.NeedsJob(key) && (JobId == null || JobId == Guid.Empty))
            yield return new ValidationResult("JobId is required for this report.", [nameof(JobId)]);
        if (AnalyticsReportTables.NeedsStage(key) && (StageId == null || StageId == Guid.Empty))
            yield return new ValidationResult("StageId is required for this report.", [nameof(StageId)]);
        if (AnalyticsReportTables.NeedsClient(key) && (ClientId == null || ClientId == Guid.Empty))
            yield return new ValidationResult("ClientId is required for this report.", [nameof(ClientId)]);
    }
}
