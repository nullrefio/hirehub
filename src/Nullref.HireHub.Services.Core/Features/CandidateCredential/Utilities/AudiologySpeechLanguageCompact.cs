using System.Text.RegularExpressions;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>
/// The Audiology and Speech-Language Pathology Interstate Compact (ASLP-IC, Chunk 66b). Privilege model: a privilege per remote state, never expanded.
///
/// <b>Provenance.</b> The map on <see cref="SourceUrl"/> (a Mapplic map whose data carries one status per state) was read on <see cref="WrittenOn"/>: "Legislation Enacted - Not Yet Issuing Privileges" 33 and "Legislation Enacted - Issuing
/// Privileges" 4, which are 36 states and one territory (the U.S. Virgin Islands, left out: the map has no tile). The map labels Maryland "ML" in its data; its title is Maryland. Louisiana, Ohio, Tennessee and West Virginia issue
/// privileges, which matches the commission's status page (https://aslpcompact.com/compact-privilege-status-update/: Louisiana and West Virginia 2025-10-28, Ohio 2026-02-09, Tennessee 2026-05-28). Compared state by state,
/// so <c>VerifiedAgainstSource</c> is true. Michigan, New Jersey and Pennsylvania have active (not enacted) legislation and are not members. Most members do not issue privileges yet, so a privilege for one of them carries a warning.
/// </summary>
public static class AudiologySpeechLanguageCompact
{
    public const string SourceUrl = "https://aslpcompact.com/compact-map/";

    public static readonly DateOnly WrittenOn = new(2026, 10, 29);

    public const string CredentialTypeName = "ASLP-IC privilege (audiology, speech-language pathology)";

    /// <summary>The 36 states that have enacted the compact.</summary>
    public static readonly IReadOnlySet<string> Members = LicensureCompactInfo.Codes(
        "AK AL AR AZ CO DE FL GA IA ID IN KS KY ME MD MN MO MS MT NC NE NH NV OK RI SC UT VA VT WA WI WY LA OH TN WV");

    /// <summary>The four states issuing privileges.</summary>
    public static readonly IReadOnlySet<string> PrivilegeStates = LicensureCompactInfo.Codes("LA OH TN WV");

    public static readonly IReadOnlySet<string> EnactedNotImplemented = LicensureCompactInfo.Codes(string.Empty);

    public static readonly LicensureCompactInfo Info = new("ASLP", "ASLP-IC", CompactModelConstants.Privilege, Members, PrivilegeStates, EnactedNotImplemented,
        [CredentialTypeName], SourceUrl, WrittenOn, VerifiedAgainstSource: true, VerifiedOn: WrittenOn);

    private static readonly Regex Pattern = new(@"\bASLP-?IC\b|\b(audiolog\w*|speech)\b.*\bcompact\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));

    /// <summary>True when the text names the ASLP-IC. A bare "SLP" never does.</summary>
    internal static bool Recognises(string? text) => LicensureCompactCatalog.Matches(Pattern, text);
}
