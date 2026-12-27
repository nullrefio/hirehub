namespace Nullref.HireHub.Services.Core.Features.Auth.Models;

public class LoginRequestModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}

public class LoginResponseModel : AbstractValidatableModel, IModel
{
    [Required]
    public string AccessToken { get; set; } = string.Empty;

    [Required]
    public DateTime ExpiresAtUtc { get; set; }

    [Required]
    public Guid UserId { get; set; }

    [Required]
    public Guid TenantId { get; set; }
}
