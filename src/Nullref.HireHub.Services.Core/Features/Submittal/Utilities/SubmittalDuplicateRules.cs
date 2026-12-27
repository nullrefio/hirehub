using System.Globalization;

namespace Nullref.HireHub.Services.Core.Features.Submittal.Utilities;

/// <summary>
/// The pure rules of duplicate / ownership protection (Chunk 58c): which submittals count as "already sent" and how the warning reads. The query lives in <see cref="SubmittalDuplicates"/>.
/// </summary>
public static class SubmittalDuplicateRules
{
    public const int DefaultOwnershipDays = 90;

    /// <summary>Only a withdrawn submittal is ignored (the agency pulled it back, so the client is not holding the candidate). A client's decline still counts: the facility has seen the candidate and re-sending is exactly what it penalises.</summary>
    public static bool Counts(SubmittalStatusConstants status) => status != SubmittalStatusConstants.Withdrawn;

    /// <summary>The earliest <c>SubmittedAt</c> that is still inside the window (inclusive: exactly N days ago still counts).</summary>
    public static DateTime Cutoff(DateTime nowUtc, int ownershipDays) => nowUtc.AddDays(-ownershipDays);

    /// <summary>The lower-cased, trimmed email used to find other records of the same person; null for a blank one.</summary>
    public static string? NormalizeEmail(string? email)
    {
        var trimmed = email?.Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>"Already submitted to Mercy Health by Devon Pike on 12 Sep (Ortiz ICU job)". The year is added when the submittal is from an earlier year; a job the caller may not see reads "(a confidential job)"; another
    /// candidate record found by email adds ", under another record with the same email".</summary>
    public static string Message(string? clientName, string? submittedByName, DateTime submittedAt, string? jobTitle, bool jobHidden, bool matchedByEmail, DateTime nowUtc)
    {
        var date = submittedAt.ToString(submittedAt.Year == nowUtc.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);
        var text = $"Already submitted to {(string.IsNullOrWhiteSpace(clientName) ? "this client" : clientName)} by {(string.IsNullOrWhiteSpace(submittedByName) ? "a colleague" : submittedByName)} on {date}";
        if (jobHidden)
            text += " (a confidential job)";
        else if (!string.IsNullOrWhiteSpace(jobTitle))
            text += $" ({jobTitle} job)";

        if (matchedByEmail)
            text += ", under another record with the same email";

        return text;
    }
}
