namespace Nullref.HireHub.Services.Core.Features.Tenant.Models;

public class CreateTenantModel : AbstractValidatableModel, IModel
{
    [Required]
    public string TenantName { get; set; } = string.Empty;

    [Required]
    public string CompanyName { get; set; } = string.Empty;

    [Required]
    public string AdminEmail { get; set; } = string.Empty;

    [Required]
    public string AdminFirstName { get; set; } = string.Empty;

    [Required]
    public string AdminLastName { get; set; } = string.Empty;

    [Required]
    public string AdminPassword { get; set; } = string.Empty;
}
