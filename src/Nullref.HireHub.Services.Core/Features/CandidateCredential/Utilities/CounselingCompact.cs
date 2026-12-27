using System.Text.RegularExpressions;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>
/// The Counseling Compact (Chunk 66b). Privilege model: a privilege per remote state, never expanded.
///
/// <b>Provenance.</b> The member list is the "List of Member states" on the map page <see cref="SourceUrl"/> (39 states and the District of Columbia, Pennsylvania the 40th), read on <see cref="WrittenOn"/>. The "live" states
/// <b>conflicted between the site's own pages</b>: the map page still says "live for licensees in Arizona, Minnesota, and Ohio", while the home page and the news page (dated up to 2026-10-19) say eleven states issue privileges (Missouri,
/// the eleventh, on 2026-10-19). The dated news is newer than the map text, so <c>PrivilegeStates</c> is the eleven: AZ AR GA IN LA MN MO OH OK TN WY. Privileges between live states are still limited by home state (a licensee applies for
/// the other live states), which this catalogue does not model. One count on the home page ("29 additional states and the District of Columbia") is one higher than the map list, so the member list is exactly the map page's, not a
/// reconciliation of the two. <c>VerifiedAgainstSource</c> is true for the lists as written; a privilege for a state outside <c>PrivilegeStates</c> carries a warning.
/// </summary>
public static class CounselingCompact
{
    public const string SourceUrl = "https://counselingcompact.gov/map/";

    public static readonly DateOnly WrittenOn = new(2026, 10, 29);

    public const string CredentialTypeName = "Counseling Compact privilege";

    /// <summary>The 40 member jurisdictions of the map page (39 states and DC).</summary>
    public static readonly IReadOnlySet<string> Members = LicensureCompactInfo.Codes(
        "AL AZ AR CO CT DE DC FL GA IN IA KS KY LA ME MN MD MS MO MT NE NV NH NJ NC ND OH OK PA RI SC SD TN UT VT VA WA WV WI WY");

    /// <summary>The eleven states that issue privileges (home page and news, 2026-10-19).</summary>
    public static readonly IReadOnlySet<string> PrivilegeStates = LicensureCompactInfo.Codes("AZ AR GA IN LA MN MO OH OK TN WY");

    public static readonly IReadOnlySet<string> EnactedNotImplemented = LicensureCompactInfo.Codes(string.Empty);

    public static readonly LicensureCompactInfo Info = new("COUNSELING", "Counseling Compact", CompactModelConstants.Privilege, Members, PrivilegeStates, EnactedNotImplemented,
        [CredentialTypeName], SourceUrl, WrittenOn, VerifiedAgainstSource: true, VerifiedOn: WrittenOn);

    private static readonly Regex Pattern = new(@"\bcounsel+ing\s+compact\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));

    /// <summary>True when the text names the Counseling Compact.</summary>
    internal static bool Recognises(string? text) => LicensureCompactCatalog.Matches(Pattern, text);
}
