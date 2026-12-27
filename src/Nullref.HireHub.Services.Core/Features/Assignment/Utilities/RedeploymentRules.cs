using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

/// <summary>What the redeployment rules need to know about the clinician whose assignment is ending (everything the matching reads, nothing demographic).</summary>
/// <param name="Availability">The availability to match against: the clinician's own row with past windows dropped, or one built from the current job when there is none (<see cref="RedeploymentRules.EffectiveAvailability"/>).</param>
/// <param name="EndDate">The last day of the ending assignment.</param>
/// <param name="LicenceStates">Two-letter codes of the states the licence map (Chunk 53c: Verified licences, a compact/NLC licence counting for every member state) says the clinician may work in on <paramref name="EndDate"/>.</param>
/// <param name="SpecialtyFromAvailability">True when the specialties are the clinician's own; false when they were taken from the current job.</param>
/// <param name="CurrentShift">The shift of the ending assignment, used when the clinician stated none.</param>
/// <param name="DoNotReturn">The clinician's active Do Not Return hits (Chunk 67b, <see cref="DoNotReturnLookup.ForCandidates"/>); a job they match is dropped. Null or empty: none.</param>
/// <param name="FacilityClient">Facility id to its client id, for the jobs being matched, so a client-scoped Do Not Return can be matched to a job (a job row carries only its facility). Null: no client is known.</param>
public sealed record RedeployContext(
    TenantEntity.CandidateAvailability Availability,
    DateOnly EndDate,
    IReadOnlySet<string> LicenceStates,
    bool SpecialtyFromAvailability,
    CandidateShiftPreferenceConstants? CurrentShift,
    IReadOnlyList<DoNotReturnHit>? DoNotReturn = null,
    IReadOnlyDictionary<Guid, Guid>? FacilityClient = null);

/// <summary>
/// The rules of the ending-soon redeployment queue (Chunk 54c), pure so they are testable without a database. Rule-based only (no AI, no demographic data, no pay): the base fit and the drops come from
/// <see cref="JobMatchRules"/> (the same rules that rank the candidate app's job matches: specialty, preferred states, date windows, minimum pay, length, shift, travel), and this adds
/// <b>one ranking term</b>, <b>licence states</b> and <b>reasons written for staff</b>.
///
/// <b>The ranking term.</b> A job that starts 1 to <see cref="StartWindowDays"/> days after the assignment's last day gets <see cref="StartBonusMax"/> points, one fewer for every extra day (so 30 for the day
/// after, 10 for the 21st). A job that starts on the end date or before, after the window, or has no start date gets none. It is a ranking term, never a drop.
///
/// <b>Licences.</b> A job in a state the clinician holds a still-valid licence for gets <see cref="LicenceBonus"/> points. Never a drop: a licence can be obtained, and the readiness check at submit time is the gate.
/// The licences come from the licence map of Chunk 53c (<see cref="LicenceStateEngine"/>): Verified licences only, a compact/NLC licence counting for every member state, an expired one for nothing.
///
/// <b>Availability.</b> A clinician who never filled in the availability form (or whose windows are all in the past) is still matched: windows in the past are ignored, and with no specialties on file the
/// current job's specialty is used, so "ICU stays ICU". A job with no reason at all to be listed is dropped.
/// </summary>
public static class RedeploymentRules
{
    public const int DefaultDays = 28;
    public const int MinDays = 1;
    public const int MaxDays = 90;

    /// <summary>The most rows the queue returns.</summary>
    public const int MaxRows = 200;

    /// <summary>How many matching jobs a row carries.</summary>
    public const int TopMatches = 3;

    /// <summary>A job starting up to this many days after the assignment's last day gets the start bonus.</summary>
    public const int StartWindowDays = 21;

    public const int StartBonusMax = 30;

    public const int LicenceBonus = 20;

    /// <summary>The <c>Ticket.Source</c> of an application made from the queue.</summary>
    public const string TicketSource = "Redeployment";

    /// <summary>The look-ahead to use: 1 to 90 days. Anything else is a 422 <c>invalid_days</c>, never a silent clamp, so the page does not claim to show a period it does not.</summary>
    public static int ValidateDays(int days)
    {
        if (days is < MinDays or > MaxDays)
            throw new CodedUnprocessableException("invalid_days", $"The look-ahead is between {MinDays} and {MaxDays} days.");

        return days;
    }

    /// <summary>Whole days from today to the last day worked (0 on the last day, negative once it has passed).</summary>
    public static int DaysLeft(DateOnly endDate, DateOnly today) => endDate.DayNumber - today.DayNumber;

    /// <summary>True for an assignment that belongs in the queue: Active today (never ended early or cancelled; started; the last day is today or later) with its last day within <paramref name="days"/> days
    /// (today plus <paramref name="days"/> included).</summary>
    public static bool IsEndingSoon(DateOnly startDate, DateOnly endDate, AssignmentStatusConstants? stored, DateOnly today, int days)
        => AssignmentRules.Derive(startDate, endDate, stored, today) == AssignmentStatusConstants.Active && DaysLeft(endDate, today) <= days;

    /// <summary>Days from the assignment's last day to the job's start date (1 = the day after); null when the job has no start date.</summary>
    public static int? StartsDaysAfterEnd(DateTime? jobStartDate, DateOnly endDate)
        => jobStartDate is { } start ? DateOnly.FromDateTime(start).DayNumber - endDate.DayNumber : null;

    /// <summary>The ranking term: <see cref="StartBonusMax"/> for a start the day after the end date, one less per day, down to <c>StartBonusMax - 20</c> on day <see cref="StartWindowDays"/>; 0 outside 1 to 21 days.</summary>
    public static int StartBonus(int? daysAfterEnd)
        => daysAfterEnd is >= 1 and <= StartWindowDays ? StartBonusMax - (daysAfterEnd.Value - 1) : 0;

    /// <summary>The availability to match with. The stored row with windows that are over dropped (an old window would drop every future job), or, when the clinician has none, a blank one. With no
    /// specialties stated, <paramref name="currentSpecialty"/> is used. The result is a throw-away object, never saved.</summary>
    public static TenantEntity.CandidateAvailability EffectiveAvailability(TenantEntity.CandidateAvailability? stored, string? currentSpecialty, DateOnly today)
    {
        var specialties = stored != null && stored.Specialties.Count > 0
            ? stored.Specialties.ToList()
            : string.IsNullOrWhiteSpace(currentSpecialty) ? [] : new List<string> { currentSpecialty.Trim() };

        return new TenantEntity.CandidateAvailability
        {
            PartyId = stored?.PartyId ?? Guid.Empty,
            Windows = stored?.Windows.Where(w => w.To >= today).Select(w => new TenantEntity.AvailabilityWindow { From = w.From, To = w.To }).ToList() ?? [],
            PreferredStates = stored?.PreferredStates.ToList() ?? [],
            Shift = stored?.Shift,
            MinWeeks = stored?.MinWeeks,
            MaxWeeks = stored?.MaxWeeks,
            MinRate = stored?.MinRate,
            RatePeriod = stored?.RatePeriod,
            Specialties = specialties,
            TravelPreference = stored?.TravelPreference,
        };
    }

    /// <summary>The state codes of a clinician's licence map (Chunk 53c) that are still covered on the last day of the assignment (<paramref name="endDate"/>): Valid today, and not ending before that
    /// day (no end date, or one on or after it). An Expired state, or one whose licences all end before the last day, is left out.</summary>
    public static HashSet<string> LicenceStates(IEnumerable<LicenceStateModel> licenceMap, DateOnly endDate)
        => licenceMap
            .Where(x => x.Status == LicenceStatusConstants.Valid && (x.ExpiresOn == null || x.ExpiresOn.Value >= endDate))
            .Select(x => x.State)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>True when one of the context's active Do Not Return hits bars the clinician from the job (Chunk 67b): the same <see cref="DoNotReturnLookup.Matches"/> every enforcement point uses. A job with no facility is never barred.</summary>
    public static bool IsDoNotReturn(TenantEntity.Job job, RedeployContext context)
        => context.DoNotReturn is { Count: > 0 } hits && hits.Any(x => DoNotReturnLookup.Matches(x, job.FacilityId, ClientOf(job.FacilityId, context.FacilityClient)));

    /// <summary>The staff-only note for each Do Not Return that kept at least one of the <paramref name="jobs"/> off the clinician's list ("Not matched at St. Mary's: Do Not Return"), one per hit, newest hit first. Never shown to a candidate.</summary>
    public static List<string> DoNotReturnNotes(IReadOnlyList<DoNotReturnHit> hits, IEnumerable<TenantEntity.Job> jobs, IReadOnlyDictionary<Guid, Guid>? facilityClient)
    {
        var list = jobs.ToList();
        return hits
            .Where(hit => list.Any(job => DoNotReturnLookup.Matches(hit, job.FacilityId, ClientOf(job.FacilityId, facilityClient))))
            .Select(hit => hit.Scope == DoNotReturnScopeConstants.Client
                ? $"Not matched at any {(string.IsNullOrWhiteSpace(hit.ClientName) ? "facility of the client" : $"{hit.ClientName} facility")}: Do Not Return"
                : $"Not matched at {hit.FacilityName}: Do Not Return")
            .Distinct()
            .ToList();
    }

    private static Guid? ClientOf(Guid? facilityId, IReadOnlyDictionary<Guid, Guid>? facilityClient)
        => facilityId is { } id && facilityClient != null && facilityClient.TryGetValue(id, out var client) ? client : null;

    /// <summary>The <c>refine</c> hook for <see cref="JobMatchFinder"/>: keeps the rules' score and drops, adds the start-window and licence terms and replaces the candidate-facing reasons with staff-facing ones.
    /// Returns null (drop) when there is no reason at all to list the job, or when the clinician is Do Not Return at the job's facility or client (Chunk 67b).</summary>
    public static JobFit? Refine(TenantEntity.Job job, JobFit baseFit, RedeployContext context)
    {
        if (IsDoNotReturn(job, context))
            return null;

        var availability = context.Availability;
        var score = baseFit.Score;
        var reasons = new List<string>();

        // Specialty (the rules already dropped a job whose specialty is not one of theirs).
        if (!string.IsNullOrWhiteSpace(job.Specialty) && availability.Specialties.Any(x => JobMatchRules.SpecialtyMatches(x, job.Specialty)))
            reasons.Add(context.SpecialtyFromAvailability ? job.Specialty.Trim() : $"{job.Specialty.Trim()}, same as the current job");

        // Licence, then (only if there is no licence reason) a preferred state.
        var jobState = USStates.FromLocation(job.Location);
        var hasLicence = jobState != null && context.LicenceStates.Contains(jobState);
        if (hasLicence)
        {
            score += LicenceBonus;
            reasons.Add($"{jobState} licence");
        }
        else if (jobState != null && availability.PreferredStates.Select(USStates.Normalize).Contains(jobState))
        {
            reasons.Add($"Prefers {jobState}");
        }

        // Shift: what they asked for, else what they work now (the rules only score the stated one).
        var jobShift = JobMatchRules.ShiftOf(job.Shift);
        var wantedShift = availability.Shift ?? context.CurrentShift;
        if (jobShift != null && jobShift == wantedShift)
        {
            if (availability.Shift == null)
                score += 10;
            reasons.Add(availability.Shift == null ? $"{ShiftWord(jobShift.Value)}, as now" : ShiftWord(jobShift.Value));
        }

        // Dates they said they are free (windows that are over were dropped).
        if (job.StartDate != null && availability.Windows.Count > 0)
            reasons.Add("Inside their availability dates");

        // The one ranking term of this chunk.
        var daysAfterEnd = StartsDaysAfterEnd(job.StartDate, context.EndDate);
        var bonus = StartBonus(daysAfterEnd);
        if (bonus > 0)
        {
            score += bonus;
            reasons.Add(daysAfterEnd == 1 ? "Starts the day after the end date" : $"Starts {daysAfterEnd} days after the end date");
        }

        // Assignment length, when they stated a range and the job is inside it.
        if (job.DurationWeeks is > 0 && (availability.MinWeeks != null || availability.MaxWeeks != null)
            && (availability.MinWeeks == null || job.DurationWeeks >= availability.MinWeeks)
            && (availability.MaxWeeks == null || job.DurationWeeks <= availability.MaxWeeks))
        {
            reasons.Add($"{job.DurationWeeks}-week assignment, the length they want");
        }

        // Chunk 68c: the rules' distance reason (the clinician's own home ZIP to the job's facility) is kept as the last reason; on its own it never lists a job.
        if (reasons.Count > 0 && baseFit.Reasons.FirstOrDefault(JobMatchRules.IsDistanceReason) is { } distance)
            reasons.Add(distance);

        return reasons.Count == 0 ? null : new JobFit(score, reasons);
    }

    /// <summary>How a shift reads in a reason: "Nights", "Days", "Rotating shifts".</summary>
    public static string ShiftWord(CandidateShiftPreferenceConstants shift) => shift switch
    {
        CandidateShiftPreferenceConstants.Night => "Nights",
        CandidateShiftPreferenceConstants.Day => "Days",
        _ => "Rotating shifts",
    };
}
