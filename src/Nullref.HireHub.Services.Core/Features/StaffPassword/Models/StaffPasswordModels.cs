namespace Nullref.HireHub.Services.Core.Features.StaffPassword.Models;

/// <summary>Body of the anonymous "is this set-password link usable?" call (M20). The token is the opaque value from the link's URL
/// fragment; it travels in the request body, never in a URL, and only its hash is ever stored.</summary>
public class ResolveStaffPasswordModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(200)]
    public string Token { get; set; } = string.Empty;
}

/// <summary>What a set-password link is worth right now. Only <see cref="StaffActionStateConstants.Valid"/> carries the first name; every other
/// state is the state alone, so a stale or forged link shows nothing about the tenant.</summary>
public class StaffPasswordLinkModel : AbstractValidatableModel, IModel
{
    [Required]
    public StaffActionStateConstants State { get; set; }

    public string? FirstName { get; set; }
}

/// <summary>Body of the anonymous "choose the password" call (M20). The password must satisfy <c>PasswordPolicy</c>.</summary>
public class SetStaffPasswordModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(200)]
    public string Token { get; set; } = string.Empty;

    [Required]
    [MaxLength(200)]
    public string Password { get; set; } = string.Empty;
}

public class StaffPasswordResultModel : AbstractValidatableModel, IModel
{
    [Required]
    public bool Succeeded { get; set; }

    [Required]
    public StaffActionStateConstants State { get; set; }

    /// <summary>The sign-in email, on success only, so the page can send the person to the sign-in form with it filled in.</summary>
    public string? Email { get; set; }
}

/// <summary>Body of the anonymous "I forgot my password" call (M20). The answer never says whether the address is known.</summary>
public class RequestStaffPasswordResetModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(300)]
    public string Email { get; set; } = string.Empty;
}
