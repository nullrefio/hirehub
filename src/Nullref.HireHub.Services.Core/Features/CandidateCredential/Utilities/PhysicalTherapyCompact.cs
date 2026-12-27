using System.Text.RegularExpressions;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>
/// The Physical Therapy (PT) Compact (Chunk 66b). A PT or PTA licensed in a member state buys a <b>privilege</b> in each remote member state (linked to the home licence); it is not one multistate licence, so a PT privilege
/// is never expanded: it counts for its own issuing state only (<see cref="LicenceKindConstants.CompactPrivilege"/>).
///
/// <b>Provenance.</b> Read from the compact map on <see cref="SourceUrl"/> on <see cref="WrittenOn"/> and compared state by state with the page's own "Member States" list (38 entries "Actively Issuing and Accepting Compact Privileges"),
/// so <c>VerifiedAgainstSource</c> is true. The page names Maine, Michigan and Rhode Island as enacted but not yet issuing (kept in <c>EnactedNotImplemented</c>, not in the list) and lists Illinois and Massachusetts as introduced only.
/// The page shows no "last updated" date, so re-check it before relying on it later. The District of Columbia is a member; territories have no tile on the map and are left out.
/// </summary>
public static class PhysicalTherapyCompact
{
    public const string SourceUrl = "https://ptcompact.org/compact-map/";

    public static readonly DateOnly WrittenOn = new(2026, 10, 29);

    public const string CredentialTypeName = "PT Compact privilege";

    /// <summary>The 38 member states that issue and accept privileges.</summary>
    public static readonly IReadOnlySet<string> Members = LicensureCompactInfo.Codes(
        "AL AK AZ AR CO CT DE DC GA IN IA KS KY LA MD MS MO MT NE NV NH NJ NC ND OH OK OR PA SC SD TN TX UT VT VA WA WV WI");

    /// <summary>Every member issues and accepts privileges, so the privilege list is the member list.</summary>
    public static readonly IReadOnlySet<string> PrivilegeStates = Members;

    public static readonly IReadOnlySet<string> EnactedNotImplemented = LicensureCompactInfo.Codes("ME MI RI");

    public static readonly LicensureCompactInfo Info = new("PT", "PT Compact", CompactModelConstants.Privilege, Members, PrivilegeStates, EnactedNotImplemented,
        [CredentialTypeName], SourceUrl, WrittenOn, VerifiedAgainstSource: true, VerifiedOn: WrittenOn);

    private static readonly Regex Pattern = new(@"\b(PT\s*Compact|PTC|physical\s+therap\w*\s+compact)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));

    /// <summary>True when the text names the PT Compact. A bare "PT" never does.</summary>
    internal static bool Recognises(string? text) => LicensureCompactCatalog.Matches(Pattern, text);
}
