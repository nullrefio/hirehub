namespace Nullref.HireHub.Services.Core.Features.Permission.Models;

public class PermissionModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public PermissionConstants Name { get; set; }
    [Required]
    public string DisplayName { get; set; } = string.Empty;
    public string? Description { get; set; }
    [Required]
    public PermissionCategoryConstants Category { get; set; }
}
