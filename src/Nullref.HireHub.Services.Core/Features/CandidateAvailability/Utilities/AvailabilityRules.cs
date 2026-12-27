using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;

/// <summary>The rules of the availability slice, shared by the candidate and staff services and the reminder job: the 30-day staleness clock, input normalisation and the entity-to-model mapping.</summary>
public static class AvailabilityRules
{
    /// <summary>An availability confirmed this many days ago (or more) is stale: the candidate gets the "Is this still right?" card and one notification.</summary>
    public const int StaleAfterDays = 30;

    public const int MaxWindows = 10;
    public const int MaxStates = 60;
    public const int MaxSpecialties = 20;
    public const int MaxWeeksAllowed = 104;
    public const decimal MaxRate = 1_000_000m;

    public static bool IsStale(DateTime confirmedAt, DateTime nowUtc) => confirmedAt <= nowUtc.AddDays(-StaleAfterDays);

    public static int DaysSince(DateTime confirmedAt, DateTime nowUtc) => Math.Max(0, (int)Math.Floor((nowUtc - confirmedAt).TotalDays));

    public static CandidateAvailabilityModel Empty() => new() { Exists = false };

    public static CandidateAvailabilityModel ToModel(this TenantEntity.CandidateAvailability row, DateTime nowUtc) => new()
    {
        Exists = true,
        Windows = row.Windows.Select(x => new AvailabilityWindowModel { From = x.From, To = x.To }).ToList(),
        PreferredStates = [.. row.PreferredStates],
        Shift = row.Shift,
        MinWeeks = row.MinWeeks,
        MaxWeeks = row.MaxWeeks,
        MinRate = row.MinRate,
        RatePeriod = row.RatePeriod,
        Specialties = [.. row.Specialties],
        TravelPreference = row.TravelPreference,
        Notes = row.Notes,
        ConfirmedAt = row.ConfirmedAt,
        DaysSinceConfirmed = DaysSince(row.ConfirmedAt, nowUtc),
        IsStale = IsStale(row.ConfirmedAt, nowUtc),
    };

    /// <summary>Checks and cleans a save request and writes it into <paramref name="row"/> (everything but the confirmation clock). Throws a coded 422 for the first problem.</summary>
    public static void Apply(TenantEntity.CandidateAvailability row, SaveCandidateAvailabilityModel model)
    {
        model.Validate();

        row.Windows = NormalizeWindows(model.Windows);
        row.PreferredStates = NormalizeList(model.PreferredStates, MaxStates, TenantEntity.CandidateAvailability.MaxLengthValues.State, "states", upperCaseShort: true);
        row.Specialties = NormalizeList(model.Specialties, MaxSpecialties, TenantEntity.CandidateAvailability.MaxLengthValues.Specialty, "specialties", upperCaseShort: false);

        if (model.Shift != null && !Enum.IsDefined(model.Shift.Value))
            throw new CodedUnprocessableException("shift_invalid", "Pick day, night or rotating.");
        if (model.TravelPreference != null && !Enum.IsDefined(model.TravelPreference.Value))
            throw new CodedUnprocessableException("travel_invalid", "Pick local, travel or both.");
        row.Shift = model.Shift;
        row.TravelPreference = model.TravelPreference;

        if (model.MinWeeks is < 1 or > MaxWeeksAllowed || model.MaxWeeks is < 1 or > MaxWeeksAllowed)
            throw new CodedUnprocessableException("weeks_out_of_range", $"An assignment length is between 1 and {MaxWeeksAllowed} weeks.");
        if (model.MinWeeks != null && model.MaxWeeks != null && model.MinWeeks > model.MaxWeeks)
            throw new CodedUnprocessableException("weeks_order", "The shortest assignment cannot be longer than the longest.");
        row.MinWeeks = model.MinWeeks;
        row.MaxWeeks = model.MaxWeeks;

        if (model.MinRate is < 0 or > MaxRate)
            throw new CodedUnprocessableException("rate_out_of_range", "Check the minimum pay.");
        if (model.MinRate != null && model.RatePeriod == null)
            throw new CodedUnprocessableException("rate_period_required", "Say whether the minimum pay is hourly, weekly, daily or annual.");
        if (model.RatePeriod != null && !Enum.IsDefined(model.RatePeriod.Value))
            throw new CodedUnprocessableException("rate_period_invalid", "Pick hourly, daily, weekly or annual.");
        // A period without an amount means nothing, so it is dropped rather than stored.
        row.MinRate = model.MinRate == null ? null : Math.Round(model.MinRate.Value, 2);
        row.RatePeriod = model.MinRate == null ? null : model.RatePeriod;

        row.Notes = string.IsNullOrWhiteSpace(model.Notes) ? null : model.Notes.Trim();
    }

    /// <summary>Windows sorted by start; overlapping or touching ones are merged into one. A window must end on or after it starts, and the years must be sane.</summary>
    private static List<TenantEntity.AvailabilityWindow> NormalizeWindows(List<AvailabilityWindowModel> windows)
    {
        if (windows.Count > MaxWindows)
            throw new CodedUnprocessableException("too_many_windows", $"Add at most {MaxWindows} date ranges.");

        foreach (var window in windows)
        {
            if (window.To < window.From)
                throw new CodedUnprocessableException("window_order", "A date range must end on or after the day it starts.");
            if (window.From.Year < 2000 || window.To.Year > 2100)
                throw new CodedUnprocessableException("window_out_of_range", "Check the dates of the range.");
        }

        var merged = new List<TenantEntity.AvailabilityWindow>();
        foreach (var window in windows.OrderBy(x => x.From).ThenBy(x => x.To))
        {
            var last = merged.Count == 0 ? null : merged[^1];
            if (last != null && window.From <= last.To.AddDays(1))
                last.To = window.To > last.To ? window.To : last.To;
            else
                merged.Add(new TenantEntity.AvailabilityWindow { From = window.From, To = window.To });
        }

        return merged;
    }

    /// <summary>Trims, drops blanks and case-insensitive duplicates (the first spelling wins), keeps the order given. Two-letter state codes are upper-cased.</summary>
    private static List<string> NormalizeList(List<string> items, int maxItems, int maxLength, string what, bool upperCaseShort)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in items)
        {
            var item = (raw ?? string.Empty).Trim();
            if (item.Length == 0)
                continue;
            if (item.Length > maxLength)
                throw new CodedUnprocessableException("item_too_long", $"An entry in {what} is longer than {maxLength} characters.");
            if (upperCaseShort && item.Length == 2)
                item = item.ToUpperInvariant();
            if (seen.Add(item))
                result.Add(item);
        }

        if (result.Count > maxItems)
            throw new CodedUnprocessableException("too_many_items", $"Pick at most {maxItems} {what}.");

        return result;
    }
}
