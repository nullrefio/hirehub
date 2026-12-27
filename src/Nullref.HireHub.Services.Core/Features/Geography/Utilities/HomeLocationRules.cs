using System.ComponentModel.DataAnnotations;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Job.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Geography.Utilities;

/// <summary>The one set of home-location validation rules (staff PUT, candidate app, Integration API), so every path gives the same messages (Chunk 68a).</summary>
public static class HomeLocationRules
{
    public const string StateMessage = "The state must be a two-letter US state code, for example TX.";
    public const string ZipMessage = "The ZIP must be 5 digits or ZIP+4, for example 97201 or 97201-1234.";

    public static IEnumerable<ValidationResult> Validate(string? city, string? state, string? postalCode, string cityMember, string stateMember, string zipMember)
    {
        if (city != null && city.Trim().Length > TenantEntity.Candidate.MaxLengthValues.HomeCity)
            yield return new ValidationResult($"The city can be at most {TenantEntity.Candidate.MaxLengthValues.HomeCity} characters.", [cityMember]);

        var trimmedState = state?.Trim();
        if (!string.IsNullOrEmpty(trimmedState) && !JobLocationState.Codes.Contains(trimmedState.ToUpperInvariant()))
            yield return new ValidationResult(StateMessage, [stateMember]);

        if (!string.IsNullOrWhiteSpace(postalCode) && !UsZip.IsWellFormed(postalCode))
            yield return new ValidationResult(ZipMessage, [zipMember]);
    }
}
