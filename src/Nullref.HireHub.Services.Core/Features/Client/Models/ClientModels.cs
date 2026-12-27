namespace Nullref.HireHub.Services.Core.Features.Client.Models;

/// <summary>
/// A staffing client (Chunk 57a): the organisation the agency places clinicians with. The three counts are for the client list: facilities that are active, jobs that are open at its facilities and
/// placements running today. Open jobs and placements are counted only for jobs the caller may see (a confidential job is never counted for someone who cannot see it). Response-only.
/// </summary>
public class ClientModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public ClientKindConstants Kind { get; set; }

    public string? Website { get; set; }

    public string? Phone { get; set; }

    public string? Notes { get; set; }

    [Required]
    public bool IsActive { get; set; }

    /// <summary>The Integration API caller's own id for the client, when it gave one.</summary>
    public string? ExternalId { get; set; }

    /// <summary>Active facilities.</summary>
    [Required]
    public int FacilityCount { get; set; }

    /// <summary>Open jobs at any of the client's facilities that the caller may see.</summary>
    [Required]
    public int OpenJobCount { get; set; }

    /// <summary>Assignments running today (started, not ended, not ended early or cancelled) at the client's facilities, on jobs the caller may see.</summary>
    [Required]
    public int ActivePlacementCount { get; set; }

    [Required]
    public DateTime CreatedAt { get; set; }

    [Required]
    public DateTime UpdatedAt { get; set; }
}

/// <summary>One site of a client (Chunk 57a). <see cref="ClientIsActive"/> is false when the whole account was retired, so a picker can hide the facility. Response-only.</summary>
public class FacilityModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public Guid ClientId { get; set; }

    [Required]
    public string ClientName { get; set; } = string.Empty;

    [Required]
    public bool ClientIsActive { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    public string? AddressLine1 { get; set; }

    public string? City { get; set; }

    public string? State { get; set; }

    public string? PostalCode { get; set; }

    /// <summary>Chunk 68a: true when the facility's ZIP has a known point (stored, or looked up from the ZIP text). False = it will not appear on maps or in distances: the ZIP is missing or not a ZIP Code Tabulation Area. Coordinates are never on the wire.</summary>
    [Required]
    public bool HasPoint { get; set; }

    public string? Phone { get; set; }

    [Required]
    public bool IsActive { get; set; }

    public string? ExternalId { get; set; }

    [Required]
    public DateTime CreatedAt { get; set; }

    [Required]
    public DateTime UpdatedAt { get; set; }
}

/// <summary>A business contact at a client (Chunk 57a), not a candidate. Response-only.</summary>
public class ClientContactModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public Guid ClientId { get; set; }

    /// <summary>Null when the contact belongs to the client as a whole.</summary>
    public Guid? FacilityId { get; set; }

    public string? FacilityName { get; set; }

    [Required]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    public string LastName { get; set; } = string.Empty;

    public string? Title { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }

    [Required]
    public ClientContactRoleConstants Role { get; set; }

    [Required]
    public bool IsPrimary { get; set; }

    [Required]
    public bool IsActive { get; set; }

    public string? Notes { get; set; }
}

/// <summary>List filter and paging for <c>GET clients</c>. <c>Search</c> (inherited) matches the client name, case-insensitively. Retired clients are left out unless <see cref="IncludeInactive"/>.
/// Implements <see cref="IValidatableObject"/> directly, like <c>AuditEntrySearchModel</c>.</summary>
public class ClientListQueryModel : PagingCriteriaModel, IValidatableObject
{
    [Required]
    public bool IncludeInactive { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => [];
}

/// <summary>The body of <c>POST clients</c> and <c>PUT clients/{id}</c>. A client is never deleted (jobs and placements point at its facilities): switch <see cref="IsActive"/> off to retire it.</summary>
public class SaveClientModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(TenantDataContext.Entity.Client.MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public ClientKindConstants Kind { get; set; } = ClientKindConstants.HealthSystem;

    [MaxLength(TenantDataContext.Entity.Client.MaxLengthValues.Website)]
    public string? Website { get; set; }

    [MaxLength(TenantDataContext.Entity.Client.MaxLengthValues.Phone)]
    public string? Phone { get; set; }

    [MaxLength(TenantDataContext.Entity.Client.MaxLengthValues.Notes)]
    public string? Notes { get; set; }

    [Required]
    public bool IsActive { get; set; } = true;

    [MaxLength(TenantDataContext.Entity.Client.MaxLengthValues.ExternalId)]
    public string? ExternalId { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Name))
            yield return new ValidationResult("A client needs a name.", [nameof(Name)]);
    }
}

/// <summary>The body of <c>POST clients/{id}/facilities</c> and <c>PUT clients/{id}/facilities/{facilityId}</c>. The name is unique within the client (409 <c>facility_name_taken</c>). The state is a two-letter US code.</summary>
public class SaveFacilityModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(TenantDataContext.Entity.Facility.MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(TenantDataContext.Entity.Facility.MaxLengthValues.AddressLine1)]
    public string? AddressLine1 { get; set; }

    [MaxLength(TenantDataContext.Entity.Facility.MaxLengthValues.City)]
    public string? City { get; set; }

    [MaxLength(TenantDataContext.Entity.Facility.MaxLengthValues.State)]
    public string? State { get; set; }

    [MaxLength(TenantDataContext.Entity.Facility.MaxLengthValues.PostalCode)]
    public string? PostalCode { get; set; }

    [MaxLength(TenantDataContext.Entity.Facility.MaxLengthValues.Phone)]
    public string? Phone { get; set; }

    [Required]
    public bool IsActive { get; set; } = true;

    [MaxLength(TenantDataContext.Entity.Facility.MaxLengthValues.ExternalId)]
    public string? ExternalId { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Name))
            yield return new ValidationResult("A facility needs a name.", [nameof(Name)]);

        var state = State?.Trim();
        if (!string.IsNullOrEmpty(state) && !Job.Utilities.JobLocationState.Codes.Contains(state.ToUpperInvariant()))
            yield return new ValidationResult("The state must be a two-letter US state code, for example TX.", [nameof(State)]);
    }
}

/// <summary>The body of <c>POST clients/{id}/contacts</c> and <c>PUT clients/{id}/contacts/{contactId}</c>. The facility, when given, must belong to the same client (422 <c>facility_not_in_client</c>).
/// Setting <see cref="IsPrimary"/> demotes the previous primary contact of the same scope (the client as a whole, or the facility).</summary>
public class SaveClientContactModel : AbstractValidatableModel, IModel
{
    public Guid? FacilityId { get; set; }

    [Required]
    [MaxLength(TenantDataContext.Entity.ClientContact.MaxLengthValues.Name)]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    [MaxLength(TenantDataContext.Entity.ClientContact.MaxLengthValues.Name)]
    public string LastName { get; set; } = string.Empty;

    [MaxLength(TenantDataContext.Entity.ClientContact.MaxLengthValues.Title)]
    public string? Title { get; set; }

    [MaxLength(TenantDataContext.Entity.ClientContact.MaxLengthValues.Email)]
    public string? Email { get; set; }

    [MaxLength(TenantDataContext.Entity.ClientContact.MaxLengthValues.Phone)]
    public string? Phone { get; set; }

    [Required]
    public ClientContactRoleConstants Role { get; set; } = ClientContactRoleConstants.Other;

    [Required]
    public bool IsPrimary { get; set; }

    [Required]
    public bool IsActive { get; set; } = true;

    [MaxLength(TenantDataContext.Entity.ClientContact.MaxLengthValues.Notes)]
    public string? Notes { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(FirstName))
            yield return new ValidationResult("A contact needs a first name.", [nameof(FirstName)]);

        if (string.IsNullOrWhiteSpace(LastName))
            yield return new ValidationResult("A contact needs a last name.", [nameof(LastName)]);

        if (!string.IsNullOrWhiteSpace(Email) && !new EmailAddressAttribute().IsValid(Email.Trim()))
            yield return new ValidationResult("That e-mail address is not valid.", [nameof(Email)]);
    }
}
