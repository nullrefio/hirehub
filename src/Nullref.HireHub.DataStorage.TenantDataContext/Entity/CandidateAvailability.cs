using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// When and how a candidate wants to work (MOBILE-APP-PLAN.md sections 6.4 and 7.1): date windows, preferred states, shift, assignment length, minimum pay, specialties, local or travel, notes.
/// One row per <see cref="Party"/> (the candidate's email in this tenant, decision D4), so it follows the person across all their applications. <see cref="ConfirmedAt"/> is the last time the
/// candidate saved or confirmed ("Still accurate") the row; recruiters see it as "Last confirmed" and, 30 days after it, the candidate is asked "Is this still right?". Write only through
/// ICandidateAvailabilityService.
/// </summary>
public class CandidateAvailability : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int State = 40;
        public const int Specialty = 80;
        public const int Notes = 1000;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>The owner; one row per candidate (unique).</summary>
    [Required]
    [Indexed(name: "CandidateAvailabilityPartyId", columnIndex: 0, isUnique: true)]
    public Guid PartyId { get; set; }

    /// <summary>The date windows, a jsonb array (CONVENTIONS.md A12), earliest first.</summary>
    [Required]
    public List<AvailabilityWindow> Windows { get; set; } = [];

    /// <summary>Preferred states or compacts as free text (e.g. "TX"), a native Postgres array.</summary>
    [Required]
    public List<string> PreferredStates { get; set; } = [];

    public CandidateShiftPreferenceConstants? Shift { get; set; }

    public int? MinWeeks { get; set; }

    public int? MaxWeeks { get; set; }

    /// <summary>The lowest pay the candidate will consider, in <see cref="RatePeriod"/> units. Currency is the tenant's; the app does not ask.</summary>
    public decimal? MinRate { get; set; }

    public CompensationPeriodConstants? RatePeriod { get; set; }

    [Required]
    public List<string> Specialties { get; set; } = [];

    public CandidateTravelPreferenceConstants? TravelPreference { get; set; }

    [MaxLength(MaxLengthValues.Notes)]
    public string? Notes { get; set; }

    /// <summary>When the candidate last saved or confirmed the row; the staleness clock. Always set (a saved row is a confirmed row).</summary>
    [Required]
    [Indexed]
    public DateTime ConfirmedAt { get; set; }

    /// <summary>The day (UTC) the "Is this still right?" notification was last raised for the current <see cref="ConfirmedAt"/>; null = not yet. Reset whenever the candidate saves or confirms.
    /// Makes the daily reminder idempotent.</summary>
    public DateTime? StaleReminderSentAt { get; set; }

    public virtual Party? Party { get; set; }
}
