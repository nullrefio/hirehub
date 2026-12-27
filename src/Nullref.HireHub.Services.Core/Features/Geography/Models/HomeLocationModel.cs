using Nullref.HireHub.Services.Core.Features.Geography.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Geography.Models;

/// <summary>
/// The body of <c>PUT candidates/{id}/home-location</c> and <c>PUT candidate/profile/home-location</c> (Chunk 68a): a candidate's home city, state and ZIP. A full replace of these three fields only (blank clears a field),
/// so it never touches the rest of the candidate. No street address exists anywhere. The ZIP gives the coordinates; the city and state are not checked against it. A well-formed ZIP that is not a ZIP Code Tabulation Area is kept
/// and the candidate reads "ZIP not recognised".
/// </summary>
public class SetCandidateHomeLocationModel : AbstractValidatableModel, IModel
{
    [MaxLength(TenantEntity.Candidate.MaxLengthValues.HomeCity)]
    public string? HomeCity { get; set; }

    /// <summary>Blank, or a two-letter US state code (50 states and DC), any case.</summary>
    public string? HomeState { get; set; }

    /// <summary>Blank, or 5 digits / ZIP+4 ("97201", "97201-1234").</summary>
    public string? HomePostalCode { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        foreach (var result in HomeLocationRules.Validate(HomeCity, HomeState, HomePostalCode, nameof(HomeCity), nameof(HomeState), nameof(HomePostalCode)))
            yield return result;
    }
}
