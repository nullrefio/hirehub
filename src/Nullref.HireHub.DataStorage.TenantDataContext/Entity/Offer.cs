using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One offer extended (or in progress toward being extended) on a Ticket
/// (TIER0-CHUNK11B-SPEC.md §4). At most one LIVE offer (Draft/PendingApproval/Approved/Extended)
/// per ticket is enforced at the service layer (Decision 4) — historical offers
/// (Rescinded/Declined/Rejected) may accumulate freely.
///
/// RenderedSubject/RenderedBody are frozen at Extend (Decision 7) — a snapshot at send time, the
/// same discipline TicketEmail already established in Chunk 9; editing OfferLetterTemplate later
/// never rewrites what a candidate was actually shown. Token is generated once at Extend
/// (Decision 8) and never rotated; it is null for every offer that never reaches Extended, which
/// is most of them — see OfferConfiguration for why a plain unique index over a mostly-null
/// column is still correct in Postgres.
/// </summary>
public class Offer : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int CompensationCurrency = 3;
        public const int Token = 64;
        public const int SignedByName = 200;
        public const int RejectionReason = 500;
        public const int RescindedReason = 500;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed]
    public Guid TicketId { get; set; }

    [Required]
    public OfferStatusConstants Status { get; set; } = OfferStatusConstants.Draft;

    [Required]
    public decimal CompensationAmount { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.CompensationCurrency)]
    public string CompensationCurrency { get; set; } = "USD";

    [Required]
    public DateTime StartDate { get; set; }

    public Guid? OfferLetterTemplateId { get; set; }

    /// <summary>Frozen at Extend (Decision 7) — never re-rendered from a later-edited
    /// template. [MaxLengthUnbounded] is an implementation-time addition not present in the
    /// spec's literal sketch (TIER0-CHUNK11B-SPEC.md § 4) — Nullref.EFCore.Extensions.ContextBase
    /// requires every string property to carry MaxLength or MaxLengthUnbounded, and a rendered
    /// letter is arbitrary-length text, same reasoning OfferLetterTemplate.Body already
    /// uses.</summary>
    [MaxLengthUnbounded]
    public string? RenderedSubject { get; set; }

    [MaxLengthUnbounded]
    public string? RenderedBody { get; set; }

    /// <summary>Generated once at Extend (Decision 8); null before then.</summary>
    [MaxLength(MaxLengthValues.Token)]
    public string? Token { get; set; }

    public DateTime? SubmittedForApprovalAt { get; set; }

    public Guid? ApprovedByUserId { get; set; }

    public DateTime? ApprovedAt { get; set; }

    public Guid? RejectedByUserId { get; set; }

    public DateTime? RejectedAt { get; set; }

    [MaxLength(MaxLengthValues.RejectionReason)]
    public string? RejectionReason { get; set; }

    public DateTime? ExtendedAt { get; set; }

    [MaxLength(MaxLengthValues.SignedByName)]
    public string? SignedByName { get; set; }

    public DateTime? SignedAt { get; set; }

    public Guid? OfferDeclineReasonId { get; set; }

    public DateTime? DeclinedAt { get; set; }

    public DateTime? RescindedAt { get; set; }

    [MaxLength(MaxLengthValues.RescindedReason)]
    public string? RescindedReason { get; set; }

    public virtual Ticket? Ticket { get; set; }

    public virtual OfferLetterTemplate? OfferLetterTemplate { get; set; }

    public virtual OfferDeclineReason? OfferDeclineReason { get; set; }
}
