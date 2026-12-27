namespace Nullref.HireHub.Services.Core.Features.Role.Models;

public class RoleModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    public List<PermissionConstants> Permissions { get; set; } = [];
    [Required]
    public bool IsEditable { get; set; }
}

public class CreateRoleModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    public List<PermissionConstants> Permissions { get; set; } = [];
}

public class UpdateRoleModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    public List<PermissionConstants> Permissions { get; set; } = [];
}
