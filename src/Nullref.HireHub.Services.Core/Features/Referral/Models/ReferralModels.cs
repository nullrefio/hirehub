using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Referral.Models;

/// <summary>What the candidate sends to make a referral link (<c>POST candidate/referrals</c>). Both fields are optional: no job means a link to the whole career site, no email means a link for anyone.</summary>
public class CreateCandidateReferralModel : AbstractValidatableModel, IModel
{
    /// <summary>The open, posted job the link is for; null for a link to the whole career site.</summary>
    public Guid? JobId { get; set; }

    /// <summary>Who the link is for, as a hint for the referrer's own list; never checked when somebody applies. Refused when it is the referrer's own address.</summary>
    [EmailAddress]
    [MaxLength(TenantEntity.Referral.MaxLengthValues.ReferredEmail)]
    public string? ReferredEmail { get; set; }
}

/// <summary>One referral link of the signed-in candidate and where it stands (<c>GET candidate/referrals</c>). The referred person's name is never shown to the referrer, only the hint the referrer typed.</summary>
public class CandidateReferralModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    /// <summary>The unguessable code in the link's <c>?ref=</c>.</summary>
    [Required]
    public string Code { get; set; } = string.Empty;

    /// <summary>The link to share, <c>{career site}/jobs/{jobId}?ref={code}</c> or <c>{career site}?ref={code}</c>; null when the deployment has no public site address.</summary>
    public string? Url { get; set; }

    public Guid? JobId { get; set; }

    /// <summary>Title of the job the link is for; null for a link to the whole career site.</summary>
    public string? JobTitle { get; set; }

    /// <summary>The hint the referrer typed when they made the link; null for a link for anyone.</summary>
    public string? ReferredEmail { get; set; }

    [Required]
    public ReferralStatusConstants Status { get; set; }

    [Required]
    public DateTime CreatedAt { get; set; }

    /// <summary>When <see cref="Status"/> last changed.</summary>
    [Required]
    public DateTime StatusChangedAt { get; set; }
}

/// <summary>The signed-in candidate's referrals, newest first (at most 100).</summary>
public class CandidateReferralListModel : AbstractValidatableModel, IModel
{
    [Required]
    public List<CandidateReferralModel> Items { get; set; } = [];
}

/// <summary>Where an application came from, on the recruiter's candidate card: who referred it (their name from their own profile, a generic label when there is none) and how far it got.</summary>
public class RecruiterReferralModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    [Required]
    public string ReferrerName { get; set; } = string.Empty;

    [Required]
    public ReferralStatusConstants Status { get; set; }
}
