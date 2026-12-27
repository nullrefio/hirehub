namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

/// <summary>Who the signed-in recruiter is, for the app's header and settings. <see cref="Permissions"/> only decides which actions the UI shows
/// or hides; every endpoint still checks the permission itself.</summary>
public class MobileStaffProfileModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid UserId { get; set; }

    [Required]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    public string LastName { get; set; } = string.Empty;

    [Required]
    public Guid TenantId { get; set; }

    [Required]
    public string TenantName { get; set; } = string.Empty;

    [Required]
    public string TenantSlug { get; set; } = string.Empty;

    public List<PermissionConstants> Permissions { get; set; } = [];
}
