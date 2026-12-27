using System.ComponentModel;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

/// <summary>
/// Where a credential requirement of a ticket comes from (Chunk 57c). Value enum (CONVENTIONS.md A3), explicit and never reused; serialized as the name. When the same credential type is asked for in more than one
/// place, the narrowest wins: the job's own row, then the facility's, then the client's.
/// </summary>
public enum CredentialRequirementSourceConstants
{
    [Display(Name = "Job")]
    [Description("The job asks for it (the job's own requirement list)")]
    Job = 0,

    [Display(Name = "Client")]
    [Description("The client asks for it for all of its facilities")]
    Client = 1,

    [Display(Name = "Facility")]
    [Description("The job's facility asks for it")]
    Facility = 2,
}

/// <summary>One credential type a client, or one of its facilities, asks for (<c>GET clients/{id}/credential-requirements</c>).</summary>
public class ClientCredentialRequirementModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid CredentialTypeId { get; set; }

    [Required]
    public string TypeName { get; set; } = string.Empty;

    [Required]
    public CredentialCategoryConstants Category { get; set; }

    /// <summary>False means "nice to have": listed on the checklist but not counted in "n/m ready".</summary>
    [Required]
    public bool IsRequired { get; set; }

    /// <summary>Null means every facility of the client; set, the facility this requirement is for.</summary>
    public Guid? FacilityId { get; set; }

    /// <summary>The facility's name when <see cref="FacilityId"/> is set.</summary>
    public string? FacilityName { get; set; }
}

/// <summary>One entry of the set a client's (or a facility's) requirements are replaced with.</summary>
public class ClientCredentialRequirementInputModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid CredentialTypeId { get; set; }

    [Required]
    public bool IsRequired { get; set; } = true;
}

/// <summary>
/// <c>PUT clients/{id}/credential-requirements</c>: the complete set for ONE scope. With <see cref="FacilityId"/> null the set replaces the client-wide requirements; with a facility of the client it replaces that
/// facility's. The other scope is left alone. Types left out are removed, new ones added, a changed <c>IsRequired</c> updated; the empty list clears the scope.
/// </summary>
public class SetClientCredentialRequirementsModel : AbstractValidatableModel, IModel
{
    /// <summary>Null edits the client-wide requirements.</summary>
    public Guid? FacilityId { get; set; }

    [Required]
    public List<ClientCredentialRequirementInputModel> Items { get; set; } = [];
}
