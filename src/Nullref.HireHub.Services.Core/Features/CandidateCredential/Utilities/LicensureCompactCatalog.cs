using System.Text.RegularExpressions;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>
/// Every compact the licence map knows (Chunk 66b), NLC first. A static catalogue in code, versioned with the app: no table, no network lookup at runtime. The NLC is multistate and is expanded by
/// <see cref="LicenceStateRules"/>; the PT, OT, ASLP-IC and Counseling compacts are privilege compacts: <see cref="RecognisePrivilege"/> tells the rules a credential is one of their privileges, and it then counts for its own
/// issuing state only.
/// </summary>
public static class LicensureCompactCatalog
{
    public static IReadOnlyList<LicensureCompactInfo> All { get; } =
    [
        NursingLicensureCompact.Info,
        PhysicalTherapyCompact.Info,
        OccupationalTherapyCompact.Info,
        AudiologySpeechLanguageCompact.Info,
        CounselingCompact.Info,
    ];

    public static LicensureCompactInfo? ByKey(string? key)
        => key == null ? null : All.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The privilege compact a credential belongs to, or null. Order: (1) the type name equals a compact's seeded type name (case-insensitive); (2) each privilege compact's own pattern on the type name, then on the issuing text. The
    /// NLC is not looked at here (the generic "compact|NLC" text is the rules' third step), and a bare "PT", "OT" or "SLP" never matches, so the seeded generic "State licence (RN, LPN, ..., PT, OT, SLP)" stays a single-state licence.
    /// </summary>
    public static LicensureCompactInfo? RecognisePrivilege(string typeName, string? issuingState)
    {
        var privileges = All.Where(x => x.Model == CompactModelConstants.Privilege).ToList();

        var exact = privileges.FirstOrDefault(x => x.CredentialTypeNames.Any(n => string.Equals(n.Trim(), typeName?.Trim(), StringComparison.OrdinalIgnoreCase)));
        if (exact != null)
            return exact;

        foreach (var text in new[] { typeName, issuingState })
        {
            var byPattern = privileges.FirstOrDefault(x => Recognises(x.Key, text));
            if (byPattern != null)
                return byPattern;
        }

        return null;
    }

    /// <summary>The API shape of one compact: its provenance, with no member list.</summary>
    public static LicenceCompactModel ToModel(LicensureCompactInfo info) => new()
    {
        Key = info.Key,
        Name = info.Name,
        Model = info.Model,
        WrittenOn = info.WrittenOn,
        Verified = info.VerifiedAgainstSource,
        VerifiedOn = info.VerifiedOn,
        SourceUrl = info.SourceUrl,
    };

    private static bool Recognises(string key, string? text) => key switch
    {
        "PT" => PhysicalTherapyCompact.Recognises(text),
        "OT" => OccupationalTherapyCompact.Recognises(text),
        "ASLP" => AudiologySpeechLanguageCompact.Recognises(text),
        "COUNSELING" => CounselingCompact.Recognises(text),
        _ => false,
    };

    internal static bool Matches(Regex regex, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        try
        {
            return regex.IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }
}
