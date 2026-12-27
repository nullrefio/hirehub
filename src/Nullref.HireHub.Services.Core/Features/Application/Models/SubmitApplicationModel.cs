namespace Nullref.HireHub.Services.Core.Features.Application.Models;

/// <summary>The anonymous public application form's submission (TIER0-CHUNK7-SPEC.md §5/§7).
/// FirstName/LastName are required (mirrors CreateCandidateModel's shape); required-question
/// enforcement (Decision 6) needs the job's own question list, so it can't be a pure
/// IValidatableObject check on this model alone — it happens inside
/// AnonymousApplicationService.Submit immediately after this model's own .Validate().</summary>
public class SubmitApplicationModel : AbstractValidatableModel, IModel
{
    [Required]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    public string LastName { get; set; } = string.Empty;

    public string? Email { get; set; }

    public string? Phone { get; set; }

    /// <summary>From the prior POST .../resume call — a storage key, not a URL.</summary>
    public string? ResumeStorageKey { get; set; }

    public string? ResumeFileName { get; set; }

    /// <summary>Keyed by CustomField.Id — the same shape Ticket.CustomFieldValues already
    /// uses.</summary>
    public Dictionary<Guid, string?> Answers { get; set; } = [];

    /// <summary>Chunk 49c: the channel the applicant arrived through. Only <c>"flyer"</c> (the printed job flyer's QR code) is
    /// recognised; it records the ticket, and a brand-new candidate, as source "Flyer / QR" instead of "Career Site". Any other
    /// value is ignored, never stored. Optional; omit for a normal career-site application.</summary>
    public string? Source { get; set; }

    /// <summary>Phase 3: the <c>?ref=</c> code of the referral link the applicant arrived through, as the career site remembered it. Optional. A code that is unknown, expired, for another job or the applicant's own (the referrer's
    /// email) is ignored without a word, so the field can never be used to probe codes or block an application; a good one ties the application to the referrer and records the source as "Referral".</summary>
    [MaxLength(40)]
    public string? ReferralCode { get; set; }

    /// <summary>Candidate-side opt-out (TIER0-CHUNK22-SPEC.md §0 Decision 14) — suppresses only
    /// AnonymousApplicationService.Submit's Tier-2 velocity/duplicate/phone-reuse heuristics
    /// (IApplicationIntegrityService.EvaluateHeuristics). It never suppresses the Tier-1
    /// same-candidate/same-job/live-ticket duplicate rule or the admin spam blocklist hard
    /// block — neither of those carries a false-positive "penalty" an opt-out is meant to
    /// waive. Default false; when true, Submit's response/timing/created-record shape is
    /// otherwise identical to the non-opted-out path.</summary>
    [Required]
    public bool OptOutOfIntegrityChecks { get; set; }
}
