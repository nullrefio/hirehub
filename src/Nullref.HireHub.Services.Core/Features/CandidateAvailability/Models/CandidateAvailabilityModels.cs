namespace Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;

/// <summary>One stretch of time the candidate can work ("Feb 1 - Apr 30"). Calendar dates, no time zone.</summary>
public class AvailabilityWindowModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateOnly From { get; set; }

    [Required]
    public DateOnly To { get; set; }
}

/// <summary>
/// A candidate's availability and preferences (<c>GET/PUT candidate/availability</c>, and the read-only staff views). <see cref="Exists"/> is false for a candidate who never filled it in: every other field is
/// then empty and <see cref="ConfirmedAt"/> is null. <see cref="IsStale"/> is the 30-day rule (<see cref="Utilities.AvailabilityRules.StaleAfterDays"/>) evaluated by the server, so the app, the web and the
/// recruiter card never disagree about it.
/// </summary>
public class CandidateAvailabilityModel : AbstractValidatableModel, IModel
{
    [Required]
    public bool Exists { get; set; }

    /// <summary>Earliest first, never overlapping.</summary>
    [Required]
    public List<AvailabilityWindowModel> Windows { get; set; } = [];

    [Required]
    public List<string> PreferredStates { get; set; } = [];

    public CandidateShiftPreferenceConstants? Shift { get; set; }

    public int? MinWeeks { get; set; }

    public int? MaxWeeks { get; set; }

    /// <summary>The lowest pay the candidate will consider, per <see cref="RatePeriod"/>.</summary>
    public decimal? MinRate { get; set; }

    public CompensationPeriodConstants? RatePeriod { get; set; }

    [Required]
    public List<string> Specialties { get; set; } = [];

    public CandidateTravelPreferenceConstants? TravelPreference { get; set; }

    public string? Notes { get; set; }

    /// <summary>The last time the candidate saved or confirmed it ("Last confirmed"); null when it does not exist.</summary>
    public DateTime? ConfirmedAt { get; set; }

    /// <summary>Whole days since <see cref="ConfirmedAt"/>; null when it does not exist.</summary>
    public int? DaysSinceConfirmed { get; set; }

    /// <summary>True when it exists and was last confirmed 30 or more days ago.</summary>
    [Required]
    public bool IsStale { get; set; }
}

/// <summary><c>PUT candidate/availability</c>: the whole set of answers replaces the stored one (a save is also a confirmation). Every field is optional; the rules (window order, 1-104 weeks, a rate needs its
/// period, list sizes) are enforced by the service as coded 422s.</summary>
public class SaveCandidateAvailabilityModel : AbstractValidatableModel, IModel
{
    [Required]
    public List<AvailabilityWindowModel> Windows { get; set; } = [];

    [Required]
    public List<string> PreferredStates { get; set; } = [];

    public CandidateShiftPreferenceConstants? Shift { get; set; }

    public int? MinWeeks { get; set; }

    public int? MaxWeeks { get; set; }

    public decimal? MinRate { get; set; }

    public CompensationPeriodConstants? RatePeriod { get; set; }

    [Required]
    public List<string> Specialties { get; set; } = [];

    public CandidateTravelPreferenceConstants? TravelPreference { get; set; }

    [MaxLength(TenantDataContext.Entity.CandidateAvailability.MaxLengthValues.Notes)]
    public string? Notes { get; set; }
}

/// <summary>What <c>GET candidate/home</c> says about availability: whether to show the "Is this still right?" card. Only a candidate who has filled it in can be stale.</summary>
public class CandidateAvailabilityPromptModel : IModel
{
    [Required]
    public bool HasAvailability { get; set; }

    public DateTime? ConfirmedAt { get; set; }

    [Required]
    public bool IsStale { get; set; }
}
