using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A self-scheduling invitation (TIER0-CHUNK10-SPEC.md §0 Decision 4) — a separate object from
/// InterviewPanel, never a special panel state. Staff proposes a set of participants and 1–10
/// candidate time options (cap enforced in the service, not the schema — same "cap enforced in
/// the service" style JobCustomField's 25-per-job cap already uses); the candidate picks exactly
/// one option through the anonymous Token link, which both creates the confirmed InterviewPanel
/// and marks this offer Fulfilled. An offer is never itself "the interview" — it's an invitation
/// that, once accepted, produces one.
/// </summary>
public class InterviewSlotOffer : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Token = 64;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "InterviewSlotOfferTicketId", columnIndex: 0)]
    public Guid TicketId { get; set; }

    /// <summary>256-bit random value, URL-safe base64 (~43 chars) — generated once at Create,
    /// never rotated (TIER0-CHUNK10-SPEC.md §0 Decision 5). Unique, indexed: this is the only way
    /// the public controller looks an offer up, so it must resolve in one query.</summary>
    [Required]
    [MaxLength(MaxLengthValues.Token)]
    [Indexed(name: "InterviewSlotOfferToken", columnIndex: 0, isUnique: true)]
    public string Token { get; set; } = string.Empty;

    [Required]
    public InterviewSlotOfferStatusConstants Status { get; set; } = InterviewSlotOfferStatusConstants.Open;

    [Required]
    public DateTime ExpiresAt { get; set; }

    /// <summary>Who proposed the times. Bare Guid, no FK — same reasoning TicketEmail.
    /// SentByUserId and TicketStageTransition.ActorUserId already use.</summary>
    [Required]
    public Guid CreatedByUserId { get; set; }

    /// <summary>The interviewers who will be on the resulting panel if/when this offer is
    /// accepted — stored here (not only inferred later) so SelectSlot doesn't need the original
    /// creator's intent re-derived from anything else. Postgres array (CONVENTIONS.md A2), same
    /// shape Candidate.Tags already uses for a scalar list.</summary>
    [Required]
    public Guid[] ParticipantUserIds { get; set; } = [];

    public virtual Ticket? Ticket { get; set; }

    public virtual ICollection<InterviewSlotOption> Options { get; set; } = new List<InterviewSlotOption>();
}
