using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>
/// The member states of the Nurse Licensure Compact (NLC), in ONE place (Chunk 53c, re-read in Chunk 66b). A compact (multistate) nursing licence lets its holder practise in every member state, so the licence map and the
/// "licensed in" filter expand a compact licence to this list. Membership changes (states join, and implement later than they enact), so keep the list, its source and its date together. The NLC is the only
/// <see cref="CompactModelConstants.Multistate"/> compact; the PT, OT, ASLP-IC and Counseling compacts are privilege compacts (see <see cref="LicensureCompactCatalog"/>) and are never expanded.
///
/// <b>Provenance.</b> Until 2026-10-29 this list was written from the author's knowledge (38 states, <c>VerifiedAgainstSource</c> false) because the source could not be fetched. On <see cref="WrittenOn"/> the official
/// implementation table (<see cref="ImplementationTableUrl"/>, "Jurisdiction / Date Implemented NLC", 43 jurisdictions, the same 43 the map page <see cref="SourceUrl"/> counts) was read and compared state by state: 40 states have an
/// implementation date on or before that day, and Guam, Massachusetts and the U.S. Virgin Islands are "TBD". The old list lacked <b>Rhode Island</b> (implemented 2024-01-08) and <b>Washington</b> (2024-01-31); both are added, so the list
/// is now the 40 states and <see cref="VerifiedAgainstSource"/> is true. Connecticut (2025-10-01) and Pennsylvania (2025-07-07) are the most recent implementers. The PDF's own "Revised" footer still says 2023-09-06 although the table
/// holds 2025 dates; the table is what was compared.
///
/// Notes: the list holds the states that issue and honour multistate licences, not states that have only passed a law. Massachusetts (law enacted, implementation date to be determined) is in <see cref="EnactedNotImplemented"/> and is NOT
/// expanded. Guam and the U.S. Virgin Islands are not US states or DC and are left out because the map has no tile for them. The District of Columbia is not a member. A compact licence of another profession is a privilege or a
/// single-state licence, never this list.
/// </summary>
public static class NursingLicensureCompact
{
    /// <summary>Where the official list lives (the member map and status page).</summary>
    public const string SourceUrl = "https://www.nursecompact.com/map.page";

    /// <summary>The official implementation-status table the list was compared with.</summary>
    public const string ImplementationTableUrl = "https://www.nursecompact.com/files/NLC_Map.pdf";

    /// <summary>The day this list was read from the source and compared state by state.</summary>
    public static readonly DateOnly WrittenOn = new(2026, 10, 29);

    /// <summary>True while <see cref="Members"/> was compared with the source on <see cref="WrittenOn"/>. Shown to staff next to the map.</summary>
    public const bool VerifiedAgainstSource = true;

    /// <summary>The two-letter codes of the member states (40 as written).</summary>
    public static readonly IReadOnlySet<string> Members = LicensureCompactInfo.Codes(
        "AL AZ AR CO CT DE FL GA ID IN IA KS KY LA ME MD MS MO MT NE NH NJ NM NC ND OH OK PA RI SC SD TN TX UT VT VA WA WV WI WY");

    /// <summary>States that have enacted the compact but did not issue multistate licences when this was written. Not part of <see cref="Members"/>.</summary>
    public static readonly IReadOnlySet<string> EnactedNotImplemented = LicensureCompactInfo.Codes("MA");

    public static readonly LicensureCompactInfo Info = new("NLC", "Nurse Licensure Compact", CompactModelConstants.Multistate, Members, Members, EnactedNotImplemented,
        ["Compact (NLC) licence"], SourceUrl, WrittenOn, VerifiedAgainstSource, VerifiedAgainstSource ? WrittenOn : null);

    public static bool IsMember(string? stateCode) => stateCode != null && Members.Contains(stateCode);
}
