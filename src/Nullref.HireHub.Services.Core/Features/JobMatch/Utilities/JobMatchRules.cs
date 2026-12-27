using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;

/// <summary>What the matching rules say about one job: the score and the reasons, or nothing when the job does not fit.</summary>
public sealed record JobFit(int Score, List<string> Reasons);

/// <summary>
/// The job-match rules (MOBILE-APP-PLAN.md section 6.2), a pure function of the candidate's availability row and one job, so the list, the digest and the tests all agree.
/// A job is dropped when it contradicts something the candidate said: its specialty is not one of theirs, its state is not one they prefer, it does not overlap any
/// of their date windows (or has already ended), or it pays clearly less than their minimum. Everything else only moves it up or down the ranking and adds a reason: shift,
/// assignment length, travel. A job with no data for a rule (no specialty, no start date, no pay) is never dropped by that rule. Pay is compared per hour (annual / 2080,
/// weekly / 40, daily / 8) with a 10% margin because the conversion is approximate.
/// </summary>
public static class JobMatchRules
{
    private const decimal PayMargin = 1.10m;

    /// <summary>Chunk 68c: the ranking points a job near home earns for a candidate who wants local work, and the points one beyond the local radius loses.</summary>
    public const int NearHomeBonus = 10;
    public const int FarFromHomePenalty = 5;

    /// <summary>Chunk 68c: the start of the distance reason, so a caller that builds its own reasons (the staff redeployment queue) can carry it over.</summary>
    public const string DistanceReasonPrefix = "About ";

    /// <summary>Chunk 68c: the distance reason when both points are in the same ZIP.</summary>
    public const string SameZipReason = "In your home ZIP";

    /// <summary>True for a reason that <see cref="Evaluate"/> wrote about distance.</summary>
    public static bool IsDistanceReason(string reason)
        => reason == SameZipReason || (reason.StartsWith(DistanceReasonPrefix, StringComparison.Ordinal) && reason.EndsWith(" mi from home", StringComparison.Ordinal));

    /// <summary>
    /// Chunk 68c: <paramref name="home"/> (the candidate's own home ZIP centre), <paramref name="jobPoint"/> (the job's facility) and <paramref name="localRadiusMiles"/> (the company setting, null = off) are optional; without both points
    /// nothing about distance is said or scored. With both, the reason "About N mi from home" is added (the candidate's own data and the job's public facility; nothing about anyone else) and the job is only ever re-ranked, never dropped:
    /// +10 when it is inside the local radius and the candidate's travel preference is Local (or not stated), -5 when it is outside the radius and they prefer Local.
    /// </summary>
    public static JobFit? Evaluate(TenantEntity.CandidateAvailability availability, TenantEntity.Job job, DateOnly today,
        GeoPoint? home = null, GeoPoint? jobPoint = null, int? localRadiusMiles = null)
    {
        var score = 0;
        var reasons = new List<string>();

        // Specialty.
        if (availability.Specialties.Count > 0 && !string.IsNullOrWhiteSpace(job.Specialty))
        {
            var jobSpecialty = job.Specialty.Trim();
            var matches = availability.Specialties.Any(x => SpecialtyMatches(x, jobSpecialty));
            if (!matches)
                return null;
            score += 40;
            reasons.Add($"Your specialty: {jobSpecialty}");
        }

        // Preferred states.
        var jobState = USStates.FromLocation(job.Location);
        if (availability.PreferredStates.Count > 0 && jobState != null)
        {
            var preferred = availability.PreferredStates.Select(USStates.Normalize).Where(x => x != null).ToHashSet();
            if (preferred.Count > 0)
            {
                if (!preferred.Contains(jobState))
                    return null;
                score += 20;
                reasons.Add($"In {jobState}, a state you prefer");
            }
        }

        // Dates: the job's span must overlap one of the windows (a job without a start date is flexible).
        if (job.StartDate != null)
        {
            var start = DateOnly.FromDateTime(job.StartDate.Value);
            var end = job.DurationWeeks is > 0 ? start.AddDays(job.DurationWeeks.Value * 7) : start;
            if (end < today)
                return null;
            if (availability.Windows.Count > 0)
            {
                if (!availability.Windows.Any(w => w.From <= end && w.To >= start))
                    return null;
                score += 25;
                reasons.Add($"Fits your dates: starts {start:MMM d}");
            }
        }

        // Pay.
        if (availability.MinRate != null && availability.RatePeriod != null)
        {
            var offered = job.CompensationMax ?? job.CompensationMin;
            if (offered != null && job.CompensationPeriod != null)
            {
                var offeredHourly = ToHourly(offered.Value, job.CompensationPeriod.Value);
                var wantedHourly = ToHourly(availability.MinRate.Value, availability.RatePeriod.Value);
                if (offeredHourly * PayMargin < wantedHourly)
                    return null;
                score += 15;
                reasons.Add("Pay meets your minimum");
            }
        }

        // Assignment length (only ranks).
        if (job.DurationWeeks is > 0 && (availability.MinWeeks != null || availability.MaxWeeks != null))
        {
            var weeks = job.DurationWeeks.Value;
            if ((availability.MinWeeks == null || weeks >= availability.MinWeeks) && (availability.MaxWeeks == null || weeks <= availability.MaxWeeks))
            {
                score += 10;
                reasons.Add($"{weeks}-week assignment, the length you want");
            }
        }

        // Shift (only ranks).
        var jobShift = ShiftOf(job.Shift);
        if (availability.Shift != null && jobShift != null)
        {
            if (jobShift == availability.Shift)
            {
                score += 10;
                reasons.Add($"{availability.Shift} shift");
            }
            else
            {
                score -= 10;
            }
        }

        // Travel (only ranks).
        var isTravel = job.EmploymentType != null && job.EmploymentType.Contains("travel", StringComparison.OrdinalIgnoreCase);
        if (isTravel && availability.TravelPreference != null)
        {
            if (availability.TravelPreference == CandidateTravelPreferenceConstants.Local)
            {
                score -= 10;
            }
            else
            {
                score += 5;
                reasons.Add("Travel assignment");
            }
        }

        // Distance (Chunk 68c, only ranks).
        if (home is { } from && jobPoint is { } to)
        {
            var miles = GeoPoints.Miles(from, to);
            reasons.Add(miles <= 0 ? SameZipReason : $"{DistanceReasonPrefix}{miles} mi from home");
            if (localRadiusMiles is { } radius && availability.TravelPreference is null or CandidateTravelPreferenceConstants.Local)
            {
                if (miles <= radius)
                    score += NearHomeBonus;
                else if (availability.TravelPreference == CandidateTravelPreferenceConstants.Local)
                    score -= FarFromHomePenalty;
            }
        }

        return new JobFit(score, reasons);
    }

    /// <summary>"ICU" matches "ICU", "icu" and "ICU Registered Nurse": a specialty of the candidate contained in the job's, or the other way round.</summary>
    public static bool SpecialtyMatches(string candidateSpecialty, string jobSpecialty)
    {
        var a = candidateSpecialty.Trim();
        var b = jobSpecialty.Trim();
        if (a.Length == 0 || b.Length == 0)
            return false;
        return a.Contains(b, StringComparison.OrdinalIgnoreCase) || b.Contains(a, StringComparison.OrdinalIgnoreCase);
    }

    public static decimal ToHourly(decimal amount, CompensationPeriodConstants period) => period switch
    {
        CompensationPeriodConstants.Hourly => amount,
        CompensationPeriodConstants.Daily => amount / 8m,
        CompensationPeriodConstants.Weekly => amount / 40m,
        CompensationPeriodConstants.Annual => amount / 2080m,
        _ => amount,
    };

    /// <summary>The shift a job's free-text shift names, or null when it does not say clearly ("7p-7a" is not guessed at).</summary>
    public static CandidateShiftPreferenceConstants? ShiftOf(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        if (text.Contains("rotat", StringComparison.OrdinalIgnoreCase))
            return CandidateShiftPreferenceConstants.Rotating;
        if (text.Contains("night", StringComparison.OrdinalIgnoreCase))
            return CandidateShiftPreferenceConstants.Night;
        if (text.Contains("day", StringComparison.OrdinalIgnoreCase))
            return CandidateShiftPreferenceConstants.Day;
        return null;
    }
}

/// <summary>US state codes and names, to compare a job's free-text location ("Austin, TX", "Dallas, Texas") with the candidate's preferred states ("TX" or "Texas").</summary>
internal static class USStates
{
    private static readonly Dictionary<string, string> ByName = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Alabama"] = "AL", ["Alaska"] = "AK", ["Arizona"] = "AZ", ["Arkansas"] = "AR", ["California"] = "CA", ["Colorado"] = "CO", ["Connecticut"] = "CT",
        ["Delaware"] = "DE", ["District of Columbia"] = "DC", ["Florida"] = "FL", ["Georgia"] = "GA", ["Hawaii"] = "HI", ["Idaho"] = "ID", ["Illinois"] = "IL",
        ["Indiana"] = "IN", ["Iowa"] = "IA", ["Kansas"] = "KS", ["Kentucky"] = "KY", ["Louisiana"] = "LA", ["Maine"] = "ME", ["Maryland"] = "MD",
        ["Massachusetts"] = "MA", ["Michigan"] = "MI", ["Minnesota"] = "MN", ["Mississippi"] = "MS", ["Missouri"] = "MO", ["Montana"] = "MT", ["Nebraska"] = "NE",
        ["Nevada"] = "NV", ["New Hampshire"] = "NH", ["New Jersey"] = "NJ", ["New Mexico"] = "NM", ["New York"] = "NY", ["North Carolina"] = "NC",
        ["North Dakota"] = "ND", ["Ohio"] = "OH", ["Oklahoma"] = "OK", ["Oregon"] = "OR", ["Pennsylvania"] = "PA", ["Rhode Island"] = "RI",
        ["South Carolina"] = "SC", ["South Dakota"] = "SD", ["Tennessee"] = "TN", ["Texas"] = "TX", ["Utah"] = "UT", ["Vermont"] = "VT", ["Virginia"] = "VA",
        ["Washington"] = "WA", ["West Virginia"] = "WV", ["Wisconsin"] = "WI", ["Wyoming"] = "WY",
    };

    private static readonly HashSet<string> Codes = new(ByName.Values, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> NameByCode = ByName.ToDictionary(x => x.Value, x => x.Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>The name of a state given its code ("OR" is "Oregon"); the code itself when unknown.</summary>
    public static string NameOf(string code) => NameByCode.TryGetValue(code, out var name) ? name : code;

    /// <summary>The two-letter code of a state given as a code or a name; null when it is neither.</summary>
    public static string? Normalize(string? value)
    {
        var text = value?.Trim().TrimEnd('.');
        if (string.IsNullOrEmpty(text))
            return null;
        if (text.Length == 2 && Codes.Contains(text))
            return text.ToUpperInvariant();
        return ByName.TryGetValue(text, out var code) ? code : null;
    }

    /// <summary>The state of a location written "City, ST", "City, ST 12345", "City, State" or just "ST"/"State"; null when none is found.</summary>
    public static string? FromLocation(string? location)
    {
        if (string.IsNullOrWhiteSpace(location))
            return null;

        var parts = location.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        for (var i = parts.Length - 1; i >= 0; i--)
        {
            var part = parts[i];
            var direct = Normalize(part);
            if (direct != null)
                return direct;

            // "TX 75001" or "Texas 75001": drop a trailing postal code.
            var words = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 1 && words[^1].All(c => char.IsDigit(c) || c == '-'))
            {
                var withoutZip = Normalize(string.Join(' ', words[..^1]));
                if (withoutZip != null)
                    return withoutZip;
            }
        }

        return null;
    }
}
