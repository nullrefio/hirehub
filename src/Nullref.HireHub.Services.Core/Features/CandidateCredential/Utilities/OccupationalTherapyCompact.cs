using System.Text.RegularExpressions;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>
/// The Occupational Therapy (OT) Compact (Chunk 66b). Privilege model like the PT Compact: a privilege per remote state, never expanded.
///
/// <b>Provenance.</b> The map on <see cref="SourceUrl"/> is a Datawrapper chart; its data table (the chart the page embeds) lists 37 states with the compact enacted ("Enacted" 27 plus "Compact Member - Issuing Privileges" 10) and was read
/// on <see cref="WrittenOn"/>. The page "Before You Apply" (https://otcompact.gov/before-you-apply/, dated 2026-10-26) lists the states that accept OT Compact applications with a start date; eleven have started on or before
/// <see cref="WrittenOn"/> (Missouri on 2026-10-26, which the map still shows as "Enacted"). <c>PrivilegeStates</c> is those eleven (a privilege can be held there today); <c>Members</c> is the 37 enacted states. Both were compared state
/// by state, so <c>VerifiedAgainstSource</c> is true. The OT Compact is still rolling out state by state: a privilege for a member state that has not opened yet carries a warning, and the list needs a re-read often.
/// </summary>
public static class OccupationalTherapyCompact
{
    public const string SourceUrl = "https://otcompact.gov/compact-map/";

    public static readonly DateOnly WrittenOn = new(2026, 10, 29);

    public const string CredentialTypeName = "OT Compact privilege";

    /// <summary>The 37 states that have enacted the compact (27 enacted, 10 issuing on the map).</summary>
    public static readonly IReadOnlySet<string> Members = LicensureCompactInfo.Codes(
        "AK AL AZ CO DE GA IA KS KY LA ME MI MO MT NC ND NE NH OK PA RI SC SD UT VT WA WY AR IN MD MN MS OH TN VA WI WV");

    /// <summary>The states accepting OT Compact applications on or before <see cref="WrittenOn"/>.</summary>
    public static readonly IReadOnlySet<string> PrivilegeStates = LicensureCompactInfo.Codes("AR IN MD MN MO MS OH TN VA WI WV");

    public static readonly IReadOnlySet<string> EnactedNotImplemented = LicensureCompactInfo.Codes(string.Empty);

    public static readonly LicensureCompactInfo Info = new("OT", "OT Compact", CompactModelConstants.Privilege, Members, PrivilegeStates, EnactedNotImplemented,
        [CredentialTypeName], SourceUrl, WrittenOn, VerifiedAgainstSource: true, VerifiedOn: WrittenOn);

    private static readonly Regex Pattern = new(@"\b(OT\s*Compact|OTC|occupational\s+therap\w*\s+compact)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));

    /// <summary>True when the text names the OT Compact. A bare "OT" never does.</summary>
    internal static bool Recognises(string? text) => LicensureCompactCatalog.Matches(Pattern, text);
}
