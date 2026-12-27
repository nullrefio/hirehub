using Nullref.HireHub.Services.Core.Features.ApiToken.Utilities;

namespace Nullref.HireHub.Services.Core.Features.ApiToken.Models;

/// <summary>An API token as the admin page lists it. Deliberately has no hash and no plaintext:
/// neither can be shown again, and the hash is a credential-equivalent for anyone able to guess
/// tokens offline, so it never leaves the service.</summary>
public class ApiTokenModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    /// <summary>From the row's CreatedTimestamp (UTC).</summary>
    [Required]
    public DateTime CreatedAt { get; set; }
    /// <summary>Display name of the admin who created it (a snapshot).</summary>
    public string? CreatedBy { get; set; }
    /// <summary>Null = the token never expires.</summary>
    public DateTime? ExpiresAt { get; set; }
    /// <summary>Best effort, updated at most once per validation-cache TTL.</summary>
    public DateTime? LastUsedAt { get; set; }
    [Required]
    public bool IsExpired { get; set; }
    /// <summary>The integration client the token acts as; null for a legacy (Chunk 45) token that was never bound.</summary>
    public Guid? IntegrationClientId { get; set; }
    /// <summary>The bound client's name, resolved from the tenant schema when listing; null when unbound.</summary>
    public string? IntegrationClientName { get; set; }
}

/// <summary>
/// Name and IntegrationClientId are required (a new token is always bound to one of the tenant's
/// integration clients; the service checks that it exists); Description and an explicit ExpiresAt are
/// optional. Expiry semantics:
/// NeverExpires stores no expiry at all, otherwise ExpiresAt (which must be in the future) if
/// given, otherwise the server default of one year. Trimming happens in the service, so the
/// length rules here are checked against the trimmed text (IValidatableObject).
/// </summary>
public class CreateApiTokenModel : AbstractValidatableModel, IModel
{
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 500;

    [Required]
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime? ExpiresAt { get; set; }
    [Required]
    public bool NeverExpires { get; set; }
    [Required]
    public Guid IntegrationClientId { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // [Required] (base) already reports a missing/whitespace-only Name.
        foreach (var result in base.Validate(validationContext))
            yield return result;

        var name = Name?.Trim() ?? string.Empty;
        if (name.Length > NameMaxLength)
            yield return new ValidationResult($"Name must be {NameMaxLength} characters or fewer.", [nameof(Name)]);

        if (Description != null && Description.Trim().Length > DescriptionMaxLength)
            yield return new ValidationResult($"Description must be {DescriptionMaxLength} characters or fewer.", [nameof(Description)]);

        if (IntegrationClientId == Guid.Empty)
            yield return new ValidationResult("An integration client is required.", [nameof(IntegrationClientId)]);

        if (!NeverExpires && ExpiresAt.HasValue && ExpiresAt.Value.ToUtcInstant() <= DateTime.UtcNow)
            yield return new ValidationResult("Expiration must be in the future.", [nameof(ExpiresAt)]);
    }
}

/// <summary>The one and only time the plaintext token is ever returned: Token is shown to the
/// admin once and never stored; ApiToken is the row as it will appear in the list.</summary>
public class CreatedApiTokenModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Token { get; set; } = string.Empty;
    [Required]
    public ApiTokenModel ApiToken { get; set; } = new();
}
