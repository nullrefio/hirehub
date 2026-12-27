using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Hotlist.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Models;

namespace Nullref.HireHub.Services.Core.Features.Export.Utilities;

/// <summary>A submittal's presented rates, for the rate columns of the submittals export.</summary>
public readonly record struct SubmittalRates(decimal? Bill, decimal? Pay);

/// <summary>
/// Chunk 59c: the candidates list and the submittals list as CSV. Pure, like <see cref="TicketGridCsv"/>.
/// <b>Candidates</b> keep the importer's five columns in its order (<c>FirstName,LastName,Email,Phone,Source</c>, <see cref="CandidateColumns"/>), so an exported file can be imported again (the importer drops the formula-guard quote, see
/// <see cref="CsvExportWriter.Unsanitize"/>). <b>Submittals</b> carry the presented bill and pay rates only when the caller passes <paramref name="rates"/>, which the service does only for a holder of ViewRates; without it the two columns do not exist.
/// </summary>
public static class ListCsv
{
    public const string CandidatesFileBase = "candidates";
    public const string SubmittalsFileBase = "submittals";
    public const string HotlistFileBase = "hotlist";

    public static readonly IReadOnlyList<string> CandidateColumns = ["FirstName", "LastName", "Email", "Phone", "Source"];

    public static CsvTable ForCandidates(IEnumerable<CandidateModel> candidates) => new(
        CandidatesFileBase,
        CandidateColumns,
        candidates.Select(x => (IReadOnlyList<object?>)new object?[] { x.FirstName, x.LastName, x.Email, x.Phone, x.Source }).ToList());

    public static CsvTable ForSubmittals(IEnumerable<SubmittalListItemModel> items, IReadOnlyDictionary<Guid, SubmittalRates>? rates)
    {
        var headers = new List<string>
        {
            "Candidate", "Job", "Client", "Facility", "Contact", "Submitted (UTC)", "Submitted by", "Status", "Client responded (UTC)", "Client response note", "Awaiting client", "No reply", "Days waiting",
        };
        if (rates != null)
            headers.AddRange(["Bill rate presented", "Pay rate presented"]);

        var rows = items
            .Select(x =>
            {
                var cells = new List<object?>
                {
                    x.CandidateName, x.JobTitle, x.ClientName, x.FacilityName, x.ContactName, x.SubmittedAt, x.SubmittedByName, x.Status, x.ClientRespondedAt, x.ClientResponseNote, x.IsAwaiting, x.IsNoReply, x.DaysWaiting,
                };
                if (rates != null)
                {
                    var found = rates.TryGetValue(x.Id, out var rate);
                    cells.Add(found ? rate.Bill : null);
                    cells.Add(found ? rate.Pay : null);
                }

                return (IReadOnlyList<object?>)cells;
            })
            .ToList();
        return new CsvTable(SubmittalsFileBase, headers, rows);
    }

    /// <summary>
    /// A hotlist (Chunk 59b) in list order: position, kind, name, detail, email, phone, the candidate's first open availability day and who added it when. Only the entries the caller may see are passed in, so a hidden candidate or
    /// job is no more in the file than on the screen. The file name carries the list's name (letters and digits, dashes between words).
    /// </summary>
    public static CsvTable ForHotlist(string hotlistName, IEnumerable<HotlistItemModel> items) => new(
        $"{HotlistFileBase}-{Slug(hotlistName)}",
        ["Position", "Type", "Name", "Detail", "Email", "Phone", "Available from", "Added by", "Added (UTC)"],
        items.Select(x => (IReadOnlyList<object?>)new object?[] { x.Ordinal, x.Kind, x.Name, x.Detail, x.Email, x.Phone, x.AvailableFrom, x.AddedByName, x.AddedAt }).ToList());

    /// <summary>The list name as a file-name part: lower-case letters and digits, one dash between runs, 40 characters at most; "list" when nothing is left.</summary>
    public static string Slug(string name)
    {
        var builder = new System.Text.StringBuilder();
        foreach (var c in name.Trim().ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
                builder.Append(c);
            else if (builder.Length > 0 && builder[^1] != '-')
                builder.Append('-');
        }

        var slug = builder.ToString().Trim('-');
        if (slug.Length > 40)
            slug = slug[..40].Trim('-');
        return slug.Length == 0 ? "list" : slug;
    }
}
