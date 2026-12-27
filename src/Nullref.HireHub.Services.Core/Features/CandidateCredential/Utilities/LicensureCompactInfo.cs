using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>
/// One interstate licensure compact, as the licence map knows it (Chunk 66b): a static, versioned entry (Decision 5 of the plan), never a table. The member lists change over time, so every entry carries where its list came from,
/// the day it was written and whether somebody compared it with that source (<see cref="VerifiedAgainstSource"/>); the UI shows that next to the map.
/// </summary>
/// <param name="Key">Short stable key: "NLC", "PT", "OT", "ASLP", "COUNSELING".</param>
/// <param name="Name">What staff call it, e.g. "PT Compact".</param>
/// <param name="Model">Whether one licence covers every member state (<see cref="CompactModelConstants.Multistate"/>, the NLC) or a privilege is bought state by state (<see cref="CompactModelConstants.Privilege"/>).</param>
/// <param name="Members">The states the compact's own site lists as members (law enacted and in the compact). For the NLC these are the states that issue and honour multistate licences, and they ARE the expansion list.</param>
/// <param name="PrivilegeStates">The states in which a privilege can be held today (issuing or accepting privileges). For the NLC this is <paramref name="Members"/>. A verified privilege for another state still counts but carries a warning.</param>
/// <param name="EnactedNotImplemented">States the site lists as enacted but not yet issuing, apart from <paramref name="Members"/>. Never expanded and never warned about as members.</param>
/// <param name="CredentialTypeNames">The seeded credential type names that mean this compact (matched case-insensitively and exactly, before any pattern).</param>
/// <param name="SourceUrl">The official page the list was read from.</param>
/// <param name="WrittenOn">The day the lists were read from the source.</param>
/// <param name="VerifiedAgainstSource">True only when a person or a session compared the lists with the source state by state on <paramref name="VerifiedOn"/>.</param>
/// <param name="VerifiedOn">The day of that comparison; null while unverified.</param>
public sealed record LicensureCompactInfo(
    string Key,
    string Name,
    CompactModelConstants Model,
    IReadOnlySet<string> Members,
    IReadOnlySet<string> PrivilegeStates,
    IReadOnlySet<string> EnactedNotImplemented,
    IReadOnlyList<string> CredentialTypeNames,
    string SourceUrl,
    DateOnly WrittenOn,
    bool VerifiedAgainstSource,
    DateOnly? VerifiedOn)
{
    /// <summary>A set of upper-case state codes from a space-separated string (keeps the long lists below readable).</summary>
    public static IReadOnlySet<string> Codes(string spaceSeparated)
        => new HashSet<string>(spaceSeparated.Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
}
