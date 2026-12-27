using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A candidate's referral link (MOBILE-APP-PLAN.md sections 7.1 and 11 phase 3): a candidate (<see cref="ReferrerPartyId"/>, their email in this tenant, decision D4) shares a link to one job or to the whole career site, and
/// when somebody applies through it the application is tied back to them. <see cref="Code"/> is the unguessable token in the link's <c>?ref=</c>; <see cref="ReferredEmail"/> is only the hint the referrer typed (who the
/// link is for), never a rule. A link without a <see cref="JobId"/> works for any job; a link without a hint can bring several applicants, the first claiming this row and each later one getting a row of its own (same
/// referrer and job, a new code). <see cref="TicketId"/> is the application it led to. Write only through ICandidateReferralService and IReferralTrackingService.
/// </summary>
public class Referral : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Code = 16;
        public const int ReferredEmail = 300;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>The candidate who shares the link. Leading column of the "my referrals" index.</summary>
    [Required]
    [Indexed(name: "ReferralReferrerPartyIdCreatedAt", columnIndex: 0)]
    public Guid ReferrerPartyId { get; set; }

    /// <summary>The job the link is for; null for a link to the whole career site.</summary>
    [Indexed]
    public Guid? JobId { get; set; }

    /// <summary>Lower-case email of the person the referrer meant the link for, when they said; a hint for the referrer's own list, not checked at apply time.</summary>
    [MaxLength(MaxLengthValues.ReferredEmail)]
    public string? ReferredEmail { get; set; }

    /// <summary>The unguessable token (upper-case base32, 12 characters from a cryptographic generator). Unique in the tenant.</summary>
    [Required]
    [MaxLength(MaxLengthValues.Code)]
    [Indexed(isUnique: true)]
    public string Code { get; set; } = string.Empty;

    [Required]
    [Indexed]
    public ReferralStatusConstants Status { get; set; } = ReferralStatusConstants.Created;

    /// <summary>The application the link led to; null until somebody applies. One ticket belongs to at most one referral.</summary>
    [Indexed]
    public Guid? TicketId { get; set; }

    [Required]
    [Indexed(name: "ReferralReferrerPartyIdCreatedAt", columnIndex: 1)]
    public DateTime CreatedAt { get; set; }

    /// <summary>When <see cref="Status"/> last changed; the expiry clock of an unused link and the "when" of the referrer's list.</summary>
    [Required]
    public DateTime StatusChangedAt { get; set; }

    public virtual Party? ReferrerParty { get; set; }

    public virtual Job? Job { get; set; }

    public virtual Ticket? Ticket { get; set; }
}
