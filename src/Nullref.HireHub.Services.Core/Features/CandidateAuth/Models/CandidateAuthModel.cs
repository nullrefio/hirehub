namespace Nullref.HireHub.Services.Core.Features.CandidateAuth.Models;

/// <summary>Body of the anonymous "email me a sign-in link" call (CANDIDATE-HUB-PLAN.md §2.2). The
/// email is validated for shape only; whether it belongs to a Candidate is never reported back.</summary>
public class RequestCandidateLinkModel : AbstractValidatableModel, IModel
{
    public const int MaxEmailLength = 300;

    [Required]
    [MaxLength(MaxEmailLength)]
    public string Email { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        // Surrounding whitespace is tolerated (the service trims it), the shape is not.
        if (!string.IsNullOrWhiteSpace(Email) && !new EmailAddressAttribute().IsValid(Email.Trim()))
            yield return new ValidationResult("Email is not a valid email address.", [nameof(Email)]);
    }
}

/// <summary>Body of the anonymous "exchange my emailed token for a session" call. The token is the
/// opaque value from the link fragment, never stored server side (only its hash is).</summary>
public class VerifyCandidateLinkModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(200)]
    public string Token { get; set; } = string.Empty;
}

/// <summary>A candidate session: the short-lived CandidateBearer JWT plus the tenant slug the
/// front end keys its session storage by (CANDIDATE-HUB-PLAN.md §2.2).</summary>
public class CandidateSessionModel : AbstractValidatableModel, IModel
{
    [Required]
    public string AccessToken { get; set; } = string.Empty;

    [Required]
    public DateTime ExpiresAtUtc { get; set; }

    [Required]
    public string TenantSlug { get; set; } = string.Empty;
}

/// <summary>One clickable "sample candidate" sign-in link for the DEMO site's login page. Carries
/// the real, single-use, unhashed token, exactly what the emailed link would hold in its
/// fragment. Only ever produced when <c>DemoSite:CandidateLinksEnabled</c> is true; the link is
/// <c>{PublicSiteBaseUrl}/careers/{TenantSlug}/my/verify#token={Token}</c>.</summary>
public class DemoCandidateLinkModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public string Email { get; set; } = string.Empty;

    /// <summary>Short human text, e.g. "Applied to Senior Backend Engineer — Onsite loop".</summary>
    [Required]
    public string Summary { get; set; } = string.Empty;

    [Required]
    public string Token { get; set; } = string.Empty;

    [Required]
    public DateTime ExpiresAtUtc { get; set; }

    [Required]
    public string TenantSlug { get; set; } = string.Empty;
}
