using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Job.Utilities;
using Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Application.Utilities;

/// <summary>
/// Maps the address the resume parser read into the home city, state and ZIP of <see cref="ParsedResumeFieldsModel"/> (Chunk 68a). The street address is never an argument, so it cannot be read, kept or logged.
/// Only a US address is mapped (country blank, or US / USA / United States); each field is taken independently and is null when it does not look right: the state must be a code or a full name of a US state or DC,
/// the ZIP must be well formed (normalised), the city is trimmed and at most 100 characters. The result is only ever offered to the user in a confirm prompt; nothing is saved from here.
/// </summary>
public static class ResumeAddressMapper
{
    public static void Apply(ParsedResumeFieldsModel target, string? country, string? region, string? municipality, string? postalCode)
    {
        if (!IsUnitedStates(country))
            return;

        var city = municipality?.Trim();
        if (!string.IsNullOrEmpty(city) && city.Length <= TenantEntity.Candidate.MaxLengthValues.HomeCity)
            target.HomeCity = city;

        var state = USStates.Normalize(region);
        if (state != null && JobLocationState.Codes.Contains(state))
            target.HomeState = state;

        target.HomePostalCode = UsZip.Normalize(postalCode);
    }

    private static bool IsUnitedStates(string? country)
    {
        if (string.IsNullOrWhiteSpace(country))
            return true;
        var key = new string(country.Where(char.IsLetter).ToArray()).ToUpperInvariant();
        return key is "US" or "USA" or "UNITEDSTATES" or "UNITEDSTATESOFAMERICA";
    }
}
