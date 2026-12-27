namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One candidate-facing time window offered on an InterviewSlotOffer — a real child row,
/// cascades with its offer.
/// </summary>
public class InterviewSlotOption : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed]
    public Guid InterviewSlotOfferId { get; set; }

    [Required]
    public DateTime Start { get; set; }

    [Required]
    public DateTime End { get; set; }

    /// <summary>Set true on exactly the option the candidate picked (TIER0-CHUNK10-SPEC.md §0
    /// Decision 4). Every other option on a Fulfilled offer stays false, preserved as a record of
    /// what was offered but not chosen — not deleted.</summary>
    [Required]
    public bool WasSelected { get; set; }

    public virtual InterviewSlotOffer? InterviewSlotOffer { get; set; }
}
