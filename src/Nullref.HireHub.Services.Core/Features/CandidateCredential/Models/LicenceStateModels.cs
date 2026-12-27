using System.ComponentModel;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

/// <summary>How a state came to be on a candidate's licence map (Chunk 53c). Value enum (CONVENTIONS.md A3), explicit and never reused; serialized as the name.</summary>
public enum LicenceKindConstants
{
    [Display(Name = "Single state")]
    [Description("A licence issued by that state itself")]
    Single = 0,

    [Display(Name = "Compact")]
    [Description("A Nurse Licensure Compact (multistate) licence that lets the holder practise in that member state")]
    Compact = 1,

    [Display(Name = "Compact privilege")]
    [Description("A verified privilege to practise in that state under a compact (PT, OT, ASLP-IC or Counseling)")]
    CompactPrivilege = 2,
}

/// <summary>How a compact grants the right to practise (Chunk 66b). Value enum, explicit and never reused; serialized as the name.</summary>
public enum CompactModelConstants
{
    [Display(Name = "Multistate licence")]
    [Description("One licence lets the holder practise in every member state (the Nurse Licensure Compact)")]
    Multistate = 0,

    [Display(Name = "Privilege per state")]
    [Description("A privilege is bought state by state and linked to a home licence (PT, OT, ASLP-IC and Counseling compacts)")]
    Privilege = 1,
}

/// <summary>Whether the licence behind a state still counts today (Chunk 53c). Value enum, explicit and never reused; serialized as the name.</summary>
public enum LicenceStatusConstants
{
    [Display(Name = "Valid")]
    [Description("Verified by staff and not past its expiry date (or with none)")]
    Valid = 0,

    [Display(Name = "Expired")]
    [Description("Verified by staff but past its expiry date: drawn on the map, never counted by the filter")]
    Expired = 1,
}

/// <summary>
/// One state on a candidate's licence map. A state appears once: if several licences point at it the best one is shown (valid before expired, a single-state licence before a compact one, a compact before a compact privilege).
/// Nothing here is a document, a licence number or a file.
/// </summary>
public class LicenceStateModel : IModel
{
    /// <summary>The upper-case two-letter code of a US state or DC.</summary>
    [Required]
    public string State { get; set; } = string.Empty;

    [Required]
    public LicenceKindConstants Kind { get; set; }

    [Required]
    public LicenceStatusConstants Status { get; set; }

    /// <summary>The last day the state is covered: the latest expiry date among the licences of the same status behind it. Null when one of them never expires.</summary>
    public DateOnly? ExpiresOn { get; set; }

    /// <summary>The name of the credential type behind the state, e.g. "Compact (NLC) licence".</summary>
    [Required]
    public string CredentialType { get; set; } = string.Empty;

    /// <summary>Which compact is behind the state: "NLC" for a compact licence, "PT", "OT", "ASLP" or "COUNSELING" for a privilege; null for a single-state licence.</summary>
    public string? CompactKey { get; set; }

    /// <summary>Set when a verified privilege is for a state that is not on its compact's list as written (staff verified the document, so it still counts: check the privilege). Null otherwise.</summary>
    public string? Warning { get; set; }
}

/// <summary>Where one compact's member list came from (Chunk 66b): shown next to the licence map so staff know which lists nobody has compared with their source.</summary>
public class LicenceCompactModel : IModel
{
    /// <summary>"NLC", "PT", "OT", "ASLP" or "COUNSELING".</summary>
    [Required]
    public string Key { get; set; } = string.Empty;

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public CompactModelConstants Model { get; set; }

    /// <summary>The day the list was read from its source.</summary>
    [Required]
    public DateOnly WrittenOn { get; set; }

    /// <summary>False while nobody has compared the list with its source.</summary>
    [Required]
    public bool Verified { get; set; }

    /// <summary>The day of that comparison; null while unverified.</summary>
    public DateOnly? VerifiedOn { get; set; }

    [Required]
    public string SourceUrl { get; set; } = string.Empty;
}

/// <summary>The answer to "which states can she work in?": a candidate's licence map (<c>GET candidates/{id}/licence-states</c>), plus where the compact member list came from.</summary>
public class CandidateLicenceStatesModel : IModel
{
    [Required]
    public Guid CandidateId { get; set; }

    /// <summary>The day the answer was worked out for (UTC). A licence that expires before this day is Expired.</summary>
    [Required]
    public DateOnly AsOf { get; set; }

    /// <summary>One entry per state, in state-code order.</summary>
    [Required]
    public List<LicenceStateModel> States { get; set; } = [];

    /// <summary>The date the compact member list was written (it changes over time).</summary>
    [Required]
    public DateOnly CompactListWrittenOn { get; set; }

    /// <summary>False while nobody has compared the compact member list with its source.</summary>
    [Required]
    public bool CompactListVerified { get; set; }

    [Required]
    public string CompactListSource { get; set; } = string.Empty;

    /// <summary>Every compact the map knows (NLC first) with where its list came from and whether it was compared with that source. The three <c>CompactList*</c> fields above stay for the NLC.</summary>
    [Required]
    public List<LicenceCompactModel> Compacts { get; set; } = [];
}
