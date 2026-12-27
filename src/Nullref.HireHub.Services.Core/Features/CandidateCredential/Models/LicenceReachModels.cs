using System.ComponentModel;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

/// <summary>Where a person stands for the state of a job (Chunk 66b): exactly one bucket each. Value enum (CONVENTIONS.md A3), explicit and never reused; serialized as the name.</summary>
public enum LicenceReachBucketConstants
{
    [Display(Name = "Licensed now")]
    [Description("A valid single-state licence for the job's state")]
    LicensedNow = 0,

    [Display(Name = "Compact privilege")]
    [Description("Valid for the job's state through a compact: a Nurse Licensure Compact licence or a verified compact privilege")]
    CompactPrivilege = 1,

    [Display(Name = "Expired, renewable")]
    [Description("Held a licence or privilege for the job's state that has expired")]
    ExpiredRenewable = 2,

    [Display(Name = "Needs a new licence")]
    [Description("Nothing on file covers the job's state")]
    NeedsNewLicence = 3,
}

/// <summary>One person in a licence-reach bucket (Chunk 66b). Names are shown, so the list is operational, not analytics.</summary>
public class LicenceReachCandidateModel : IModel
{
    /// <summary>The person's first candidate record (by last name, first name, id) when several candidate rows share an e-mail.</summary>
    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public LicenceReachBucketConstants Bucket { get; set; }

    /// <summary>One line on why, e.g. "Texas licence, valid until 3 Oct 2027", "PT Compact privilege for OR", "Oregon licence expired 30 days ago" or "No licence for OR on file".</summary>
    [Required]
    public string Reason { get; set; } = string.Empty;

    /// <summary>The last day the state is covered; null for none (no licence) or one that never expires.</summary>
    public DateOnly? ExpiresOn { get; set; }

    /// <summary>"NLC", "PT", "OT", "ASLP" or "COUNSELING" when a compact is behind the state; null otherwise.</summary>
    public string? CompactKey { get; set; }

    /// <summary>True when the person already has a ticket (an application or submittal) on this job.</summary>
    [Required]
    public bool AlreadyOnJob { get; set; }
}

public class LicenceReachBucketModel : IModel
{
    [Required]
    public LicenceReachBucketConstants Bucket { get; set; }

    /// <summary>Everyone in the bucket, whatever the list below holds.</summary>
    [Required]
    public int Count { get; set; }

    /// <summary>True when <see cref="Candidates"/> holds only the first 100 of <see cref="Count"/>.</summary>
    [Required]
    public bool Truncated { get; set; }

    [Required]
    public List<LicenceReachCandidateModel> Candidates { get; set; } = [];
}

/// <summary>
/// Who could be sent to a job by licence (<c>GET jobs/{id}/licence-reach</c>, Chunk 66b): the people whose specialty matches the job's, in four buckets by what they hold for the job's US state. All counts are people (one per e-mail).
/// </summary>
public class LicenceReachModel : IModel
{
    [Required]
    public Guid JobId { get; set; }

    /// <summary>The upper-case state code of the job's location; null when the location has no US state.</summary>
    public string? JobState { get; set; }

    /// <summary>The job's specialty; null when it has none (then everyone with an e-mail is in the pool).</summary>
    public string? Specialty { get; set; }

    /// <summary>The day it was worked out for (UTC). A licence that expires before this day is Expired.</summary>
    [Required]
    public DateOnly AsOf { get; set; }

    /// <summary>The people in the pool; the four bucket counts add up to it.</summary>
    [Required]
    public int Total { get; set; }

    /// <summary>The four buckets in enum order when <see cref="JobState"/> is set; empty otherwise.</summary>
    [Required]
    public List<LicenceReachBucketModel> Buckets { get; set; } = [];

    /// <summary>Why there are no buckets (a job whose location has no US state); null otherwise.</summary>
    public string? Message { get; set; }

    /// <summary>Where the compact lists behind this job's state came from: only the compacts that touched a person's entry for the state.</summary>
    [Required]
    public List<LicenceCompactModel> Compacts { get; set; } = [];
}
