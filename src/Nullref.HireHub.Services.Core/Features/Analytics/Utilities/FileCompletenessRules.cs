using System.Globalization;
using System.Text.RegularExpressions;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>One wallet credential as the completeness rule reads it: its status, its expiry, the day it was uploaded and the day staff last reviewed it (null while unreviewed).</summary>
public readonly record struct FileCredential(CandidateCredentialStatusConstants Status, DateOnly? ExpiresOn, DateOnly UploadedOn, DateOnly? ReviewedOn);

/// <summary>The verdict for one item of a file: <see cref="Gap"/> is null when the item was held on every day; <see cref="ExpiresOn"/> is the expiry of the credential a lapse rests on.</summary>
public readonly record struct FileItemVerdict(FileGapConstants? Gap, DateOnly? ExpiresOn);

/// <summary>One credential the job requires, after the job/facility/client merge, with the day its requirement row was created.</summary>
public readonly record struct FileRequiredItem(Guid TypeId, string Name, DateOnly CreatedOn);

/// <summary>A credential type that carries a role (<c>CredentialType.Role</c>).</summary>
public readonly record struct FileRoleType(Guid TypeId, string Name);

/// <summary>One placement of one month, judged: whether its file was complete.</summary>
public readonly record struct FilePlacement(DateOnly Month, FileCompletenessAssignmentTypeConstants AssignmentType, bool Complete);

/// <summary>
/// The pure rules of the personnel-file completeness report (Chunk 70, DATA-INSIGHTS-CHUNK70-SPEC.md), so each is tested without a database.
///
/// <b>The measures</b> (checked 2026-10-29). Joint Commission Health Care Staffing Services <b>HCSS-6 "Completeness of Personnel File - Per Diem"</b> (v2027A, https://manual.jointcommission.org/releases/HCSS2027A/MIF0125.html; same shape in v2025B,
/// https://manual.jointcommission.org/releases/HCSS2025B/MIF0125.html): numerator "Per diem clinical placements with a personnel file meeting all required components of a complete personnel file" (Job Appropriate Credentials, Evidence of Current Competency,
/// Background Check); denominator "Per diem clinical placements for the reporting month"; excluded: international placements, non-clinical placements, travel staff assignments. <b>HCSS-7 "Completeness of Personnel File - Travel"</b> (title per the v2026A index,
/// https://manual.jointcommission.org/releases/HCSS2026A/HealthCareStaffingServices.html; text per v2024A, https://manual.jointcommission.org/releases/HCSS2024A/MIF1358.html): the same three components over "Travel clinical placements for the reporting month";
/// excluded: international placements, non-clinical placements, per diem staff assignments. Data elements: Job Appropriate Credentials (https://manual.jointcommission.org/releases/HCSS2026A/DataElem0185.html: missing or expired is "No"),
/// Competency (https://manual.jointcommission.org/releases/HCSS2025A/DataElem0179.html: done at hire and annually; missing or expired is "No"), Background Check (https://manual.jointcommission.org/releases/HCSS2026A/DataElem0177.html: done before hire and did not
/// disqualify; missing or expired is "No"), Assignment Type (https://manual.jointcommission.org/releases/HCSS2025B/DataElem0832.html: "PRN" and day-to-day shift work are per diem; contractual multi-week assignments are travel) and Placement Type
/// (https://manual.jointcommission.org/releases/HCSS2025B/DataElem0836.html: a clinical placement that works no hours in the period is not counted).
///
/// <b>What HireHub does with it.</b> The assignment type is read from the job's free-text employment type (<see cref="AssignmentTypeOf"/>); an employment type that is neither is Unclassified and in neither measure. A placement is an assignment that is not
/// cancelled and has at least one day worked in the month (<see cref="Window"/>). Its file is complete when the job's required credentials (after the job, facility and client merge, counting only requirement rows that existed), a competency record and a
/// background check were each held on EVERY day worked in the month (<see cref="JudgeItem"/>), "missing or expired" being "No". HireHub stores no discipline or clinical flag and no country: every placement is treated as clinical and domestic.
/// Strata by firm size (6a to 6d), sampling and the quarterly roll-up are not implemented. A stratum under <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> placements shows its count only.
/// </summary>
public static partial class FileCompletenessRules
{
    /// <summary>The trend always spans this many months, ending with the selected one.</summary>
    public const int TrendMonths = 12;

    /// <summary>Months before this year are refused: they predate the product and a 12-month trend behind them would overflow.</summary>
    private const int FirstYear = 2000;

    [GeneratedRegex(@"per[\s-]?diem|\bprn\b", RegexOptions.CultureInvariant)]
    private static partial Regex PerDiemPattern();

    [GeneratedRegex(@"travel|locum|contract|\b\d+[\s-]?weeks?\b", RegexOptions.CultureInvariant)]
    private static partial Regex TravelPattern();

    /// <summary>Per diem or travel from the free-text employment type, lower-cased, first match wins: per diem or PRN is PerDiem; travel, locum, contract and "13-week" style text is Travel; anything else, blank included, is Unclassified.</summary>
    public static FileCompletenessAssignmentTypeConstants AssignmentTypeOf(string? employmentType)
    {
        if (string.IsNullOrWhiteSpace(employmentType))
            return FileCompletenessAssignmentTypeConstants.Unclassified;

        var text = employmentType.Trim().ToLowerInvariant();
        if (PerDiemPattern().IsMatch(text))
            return FileCompletenessAssignmentTypeConstants.PerDiem;

        return TravelPattern().IsMatch(text) ? FileCompletenessAssignmentTypeConstants.Travel : FileCompletenessAssignmentTypeConstants.Unclassified;
    }

    /// <summary>The first day of the month in <paramref name="text"/> (<c>yyyy-MM</c>); blank is the last complete month. <paramref name="error"/> says what is wrong (bad text, a future month, before 2000) and the result is then default.</summary>
    public static DateOnly ParseMonth(string? text, DateOnly today, out string? error)
    {
        error = null;
        var thisMonth = SourceSpendRules.FirstOfMonth(today);
        if (string.IsNullOrWhiteSpace(text))
            return thisMonth.AddMonths(-1);

        if (!DateOnly.TryParseExact(text.Trim() + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month))
        {
            error = "The month must be written yyyy-MM, for example 2026-09.";
            return default;
        }

        if (month > thisMonth)
        {
            error = "The month must not be in the future.";
            return default;
        }

        if (month.Year < FirstYear)
        {
            error = $"The month must not be before {FirstYear}.";
            return default;
        }

        return month;
    }

    /// <summary>The days of the month an assignment was worked: from the later of its start and the month's first day to the earliest of its end (the last day worked), the month's last day and today. Null when no day was worked (the placement is not counted).</summary>
    public static (DateOnly From, DateOnly To)? Window(DateOnly start, DateOnly end, DateOnly month, DateOnly today)
    {
        var first = SourceSpendRules.FirstOfMonth(month);
        var last = SourceSpendRules.LastOfMonth(month);
        var from = start > first ? start : first;
        var to = new[] { end, last, today }.Min();
        return from > to ? null : (from, to);
    }

    /// <summary>"HCSS-6" (per diem), "HCSS-7" (travel); null for Unclassified.</summary>
    public static string? MeasureId(FileCompletenessAssignmentTypeConstants type) => type switch
    {
        FileCompletenessAssignmentTypeConstants.PerDiem => "HCSS-6",
        FileCompletenessAssignmentTypeConstants.Travel => "HCSS-7",
        _ => null,
    };

    public static string Label(FileCompletenessAssignmentTypeConstants type) => type switch
    {
        FileCompletenessAssignmentTypeConstants.PerDiem => "Per diem",
        FileCompletenessAssignmentTypeConstants.Travel => "Travel",
        _ => "Unclassified",
    };

    /// <summary>The report's reason for a readiness reason.</summary>
    public static FileGapConstants GapOf(CredentialReadinessReasonConstants reason) => reason switch
    {
        CredentialReadinessReasonConstants.Expired => FileGapConstants.Expired,
        CredentialReadinessReasonConstants.Unverified => FileGapConstants.Unverified,
        CredentialReadinessReasonConstants.ExpiresBeforeEnd => FileGapConstants.LapsedDuringMonth,
        _ => FileGapConstants.Missing,
    };

    /// <summary>The gap in a few plain words ("missing", "lapsed during the month").</summary>
    public static string GapText(FileGapConstants gap) => gap switch
    {
        FileGapConstants.Missing => "missing",
        FileGapConstants.Expired => "expired",
        FileGapConstants.Unverified => "not verified in time",
        FileGapConstants.LapsedDuringMonth => "lapsed during the month",
        FileGapConstants.NoRequirementsSet => "job lists no required credentials",
        _ => "no document type set up",
    };

    /// <summary>The name of a component, for a gap that is about no single credential type.</summary>
    public static string ComponentText(FileComponentConstants component) => component switch
    {
        FileComponentConstants.JobCredentials => "Job credentials",
        FileComponentConstants.Competency => "Competency",
        _ => "Background check",
    };

    /// <summary>"Background check (missing)": a gap for a message or a CSV cell.</summary>
    public static string Describe(FileGapModel gap) => $"{gap.Name} ({GapText(gap.Gap)})";

    /// <summary>
    /// Was one item (one credential type, or one role with several types) held on every day from <paramref name="appliesFrom"/> to <paramref name="appliesTo"/>? Null when yes. Only credentials uploaded on or before <paramref name="appliesFrom"/> count;
    /// a Verified one that staff reviewed after <paramref name="appliesFrom"/> counts as merely Submitted (not verified in time); a Rejected one never counts. The verdict is <see cref="CredentialReadinessRules.Evaluate"/> with the check date at
    /// <paramref name="appliesFrom"/> and the job end at <paramref name="appliesTo"/>, so a credential that expires on the last day worked is fine and one that expires earlier lapsed during the month.
    /// </summary>
    public static FileItemVerdict Judge(IEnumerable<FileCredential> held, DateOnly appliesFrom, DateOnly appliesTo)
    {
        var onFile = held
            .Where(x => x.UploadedOn <= appliesFrom)
            .Select(x => new ReadinessCredential(
                x.Status == CandidateCredentialStatusConstants.Verified && x.ReviewedOn is { } reviewed && reviewed > appliesFrom ? CandidateCredentialStatusConstants.Submitted : x.Status,
                x.ExpiresOn))
            .ToList();

        var verdict = CredentialReadinessRules.Evaluate(onFile, appliesFrom, appliesTo);
        if (verdict.Reason is not { } reason)
            return new FileItemVerdict(null, null);

        var gap = GapOf(reason);
        return new FileItemVerdict(gap, gap is FileGapConstants.Expired or FileGapConstants.LapsedDuringMonth ? verdict.ExpiresOn : null);
    }

    /// <summary><see cref="Judge"/> without the expiry.</summary>
    public static FileGapConstants? JudgeItem(IEnumerable<FileCredential> held, DateOnly appliesFrom, DateOnly appliesTo) => Judge(held, appliesFrom, appliesTo).Gap;

    /// <summary>
    /// The gaps of one placement's file for its window of the month; empty means complete. <paramref name="required"/> are the job's required credentials (a requirement applies from the day its row was created, so one created after the window is
    /// ignored and one created inside it applies from that day); none left is the gap <see cref="FileGapConstants.NoRequirementsSet"/> (HCSS: unable to determine is "No"). <paramref name="roleTypes"/> are the credential types per role; a role with no type is the
    /// gap <see cref="FileGapConstants.NoTypeConfigured"/>, otherwise any one type that was held satisfies it. <paramref name="held"/> returns the candidate's credentials of a type.
    /// </summary>
    public static List<FileGapModel> JudgeFile(
        (DateOnly From, DateOnly To) window,
        IEnumerable<FileRequiredItem> required,
        IReadOnlyDictionary<CredentialTypeRoleConstants, IReadOnlyList<FileRoleType>> roleTypes,
        Func<Guid, IEnumerable<FileCredential>> held)
    {
        var gaps = new List<FileGapModel>();

        var applicable = required.Where(x => x.CreatedOn <= window.To).OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (applicable.Count == 0)
        {
            gaps.Add(new FileGapModel { Component = FileComponentConstants.JobCredentials, Name = ComponentText(FileComponentConstants.JobCredentials), Gap = FileGapConstants.NoRequirementsSet });
        }

        foreach (var item in applicable)
        {
            var from = item.CreatedOn > window.From ? item.CreatedOn : window.From;
            var verdict = Judge(held(item.TypeId), from, window.To);
            if (verdict.Gap is { } gap)
                gaps.Add(new FileGapModel { Component = FileComponentConstants.JobCredentials, CredentialTypeId = item.TypeId, Name = item.Name, Gap = gap, ExpiresOn = verdict.ExpiresOn });
        }

        foreach (var (role, component) in new[] { (CredentialTypeRoleConstants.Competency, FileComponentConstants.Competency), (CredentialTypeRoleConstants.BackgroundCheck, FileComponentConstants.BackgroundCheck) })
        {
            var types = roleTypes.TryGetValue(role, out var found) ? found : [];
            if (types.Count == 0)
            {
                gaps.Add(new FileGapModel { Component = component, Name = ComponentText(component), Gap = FileGapConstants.NoTypeConfigured });
                continue;
            }

            var verdict = Judge(types.SelectMany(x => held(x.TypeId)), window.From, window.To);
            if (verdict.Gap is { } gap)
                gaps.Add(new FileGapModel { Component = component, CredentialTypeId = types.Count == 1 ? types[0].TypeId : null, Name = types.Count == 1 ? types[0].Name : ComponentText(component), Gap = gap, ExpiresOn = verdict.ExpiresOn });
        }

        return gaps;
    }

    /// <summary>
    /// The twelve months of the trend (oldest first, ending with <paramref name="month"/>) with per diem then travel in each. Each stratum has its placement count; the complete count and the rate are withheld (null) when the count is under
    /// <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> (<c>IsSuppressed</c> is set for 1 to 4; with no placement there is nothing to withhold). The measure id is filled only when <paramref name="showMeasureIds"/>.
    /// </summary>
    public static List<FileCompletenessMonthModel> Summarise(IEnumerable<FilePlacement> placements, DateOnly month, DateOnly today, bool showMeasureIds)
    {
        var all = placements.ToList();
        var thisMonth = SourceSpendRules.FirstOfMonth(today);
        var result = new List<FileCompletenessMonthModel>();
        for (var i = TrendMonths - 1; i >= 0; i--)
        {
            var first = month.AddMonths(-i);
            result.Add(new FileCompletenessMonthModel
            {
                Month = first,
                IsMonthComplete = first < thisMonth,
                Strata =
                [
                    Stratum(all.Where(x => x.Month == first), FileCompletenessAssignmentTypeConstants.PerDiem, showMeasureIds),
                    Stratum(all.Where(x => x.Month == first), FileCompletenessAssignmentTypeConstants.Travel, showMeasureIds),
                ],
            });
        }

        return result;
    }

    private static FileCompletenessStratumModel Stratum(IEnumerable<FilePlacement> ofMonth, FileCompletenessAssignmentTypeConstants type, bool showMeasureIds)
    {
        var mine = ofMonth.Where(x => x.AssignmentType == type).ToList();
        var n = mine.Count;
        var complete = mine.Count(x => x.Complete);
        var suppressed = n is > 0 and < AnalyticsSuppressionHelper.MinimumSampleSize;
        return new FileCompletenessStratumModel
        {
            AssignmentType = type,
            Label = Label(type),
            MeasureId = showMeasureIds ? MeasureId(type) : null,
            Denominator = n,
            Numerator = n >= AnalyticsSuppressionHelper.MinimumSampleSize ? complete : null,
            Rate = AnalyticsSuppressionHelper.SuppressRate(n, n == 0 ? null : Math.Round((decimal)complete / n, 4)),
            IsSuppressed = suppressed,
        };
    }

    /// <summary>The placements counted in neither measure, with each distinct employment text and how often it occurs, most common first: "Permanent (3)". A blank text is "Not set".</summary>
    public static FileCompletenessUnclassifiedModel Unclassified(IEnumerable<string?> employmentTypes)
    {
        var texts = employmentTypes.Select(x => string.IsNullOrWhiteSpace(x) ? "Not set" : x.Trim()).ToList();
        return new FileCompletenessUnclassifiedModel
        {
            Count = texts.Count,
            EmploymentTypes = texts
                .GroupBy(x => x, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => $"{g.Key} ({g.Count()})")
                .ToList(),
        };
    }
}
