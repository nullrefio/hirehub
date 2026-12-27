namespace Nullref.HireHub.Services.Core.Features.MobileAuth.Models;

/// <summary>One agency (tenant) in the app's agency search: what a candidate needs to recognise it. Public by design (every tenant has a careers site).</summary>
public class AgencyModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>Public tenant slug: the one the sign-in calls take.</summary>
    [Required]
    public string Slug { get; set; } = string.Empty;

    public string? LogoUrl { get; set; }
}

/// <summary>Body of <c>POST auth/candidate/request-link</c>. Whether the email belongs to a candidate of the agency is never reported back.</summary>
public class CandidateMobileRequestLinkModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(DataStorage.AdminDataContext.Entity.Tenant.MaxLengthValues.Slug)]
    public string TenantSlug { get; set; } = string.Empty;

    [Required]
    [MaxLength(CandidateAuth.Models.RequestCandidateLinkModel.MaxEmailLength)]
    public string Email { get; set; } = string.Empty;

    /// <summary>Optional here (no session is created yet); the verify calls carry the device that signs in.</summary>
    public MobileDeviceInfoModel? Device { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (!string.IsNullOrWhiteSpace(Email) && !new EmailAddressAttribute().IsValid(Email.Trim()))
            yield return new ValidationResult("Email is not a valid email address.", [nameof(Email)]);
    }
}

/// <summary>Body of <c>POST auth/candidate/verify</c>: the token from the link fragment.</summary>
public class CandidateMobileVerifyModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(DataStorage.AdminDataContext.Entity.Tenant.MaxLengthValues.Slug)]
    public string TenantSlug { get; set; } = string.Empty;

    [Required]
    [MaxLength(200)]
    public string Token { get; set; } = string.Empty;

    [Required]
    public MobileDeviceInfoModel Device { get; set; } = new();
}

/// <summary>Body of <c>POST auth/candidate/verify-code</c>: the 6-digit code from the email, with the address it was sent to.</summary>
public class CandidateMobileVerifyCodeModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(DataStorage.AdminDataContext.Entity.Tenant.MaxLengthValues.Slug)]
    public string TenantSlug { get; set; } = string.Empty;

    [Required]
    [MaxLength(CandidateAuth.Models.RequestCandidateLinkModel.MaxEmailLength)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [MaxLength(32)]   // paste tolerance: the service trims, then requires exactly 6 digits
    public string Code { get; set; } = string.Empty;

    [Required]
    public MobileDeviceInfoModel Device { get; set; } = new();
}

/// <summary>A candidate signed in on a device: the candidate access JWT (CandidateBearer, audience hirehub-candidate, 60 minutes by default), the
/// rotating refresh token, and who/where the session is for.</summary>
public class CandidateLoginResponseModel : MobileTokensModel
{
    [Required]
    public string TenantSlug { get; set; } = string.Empty;

    [Required]
    public string TenantName { get; set; } = string.Empty;

    [Required]
    public string Email { get; set; } = string.Empty;
}

/// <summary>One sample candidate in the demo account picker (<c>GET auth/candidate/demo-accounts</c>). Never carries an email: <see cref="Key"/> is the opaque
/// stable id (the candidate id, 32 hex digits) that <c>POST auth/candidate/demo-login</c> maps back to the address on the server.</summary>
public class DemoCandidateAccountModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Key { get; set; } = string.Empty;

    [Required]
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Short text about the candidate's applications, e.g. "Applied to Night-shift RN — Interview"; null when there is nothing to say.</summary>
    public string? Headline { get; set; }
}

/// <summary>Body of <c>POST auth/candidate/demo-login</c> (demo only): the sample candidate chosen from the demo accounts, signed in without email or code.</summary>
public class CandidateMobileDemoLoginModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(DataStorage.AdminDataContext.Entity.Tenant.MaxLengthValues.Slug)]
    public string TenantSlug { get; set; } = string.Empty;

    [Required]
    [MaxLength(64)]
    public string Key { get; set; } = string.Empty;

    [Required]
    public MobileDeviceInfoModel Device { get; set; } = new();
}

