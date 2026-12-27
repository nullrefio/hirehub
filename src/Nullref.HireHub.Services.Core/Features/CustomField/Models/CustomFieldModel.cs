namespace Nullref.HireHub.Services.Core.Features.CustomField.Models;

public class CustomFieldModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public CustomFieldTypeConstants Type { get; set; }
    [Required]
    public bool IsRequired { get; set; }
    [Required]
    public int DisplayOrder { get; set; }

    /// <summary>See CustomField.IsConfidential (TIER0-CHUNK2-SPEC.md).</summary>
    [Required]
    public bool IsConfidential { get; set; }

    /// <summary>See CustomField.GhostText. Null when the field has no placeholder.</summary>
    public string? GhostText { get; set; }
}

public class CreateCustomFieldModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public CustomFieldTypeConstants Type { get; set; }
    [Required]
    public bool IsRequired { get; set; }
    [Required]
    public int DisplayOrder { get; set; }
    [Required]
    public bool IsConfidential { get; set; }

    /// <summary>Optional placeholder text; trimmed on save, blank becomes null.</summary>
    public string? GhostText { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (GhostText is not null && GhostText.Trim().Length > TenantDataContext.Entity.CustomField.MaxLengthValues.GhostText)
            yield return new ValidationResult($"Ghost text must be {TenantDataContext.Entity.CustomField.MaxLengthValues.GhostText} characters or fewer.", [nameof(GhostText)]);
    }
}

public class UpdateCustomFieldModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public bool IsRequired { get; set; }
    [Required]
    public int DisplayOrder { get; set; }
    [Required]
    public bool IsConfidential { get; set; }

    /// <summary>Optional placeholder text; trimmed on save, blank becomes null.</summary>
    public string? GhostText { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (GhostText is not null && GhostText.Trim().Length > TenantDataContext.Entity.CustomField.MaxLengthValues.GhostText)
            yield return new ValidationResult($"Ghost text must be {TenantDataContext.Entity.CustomField.MaxLengthValues.GhostText} characters or fewer.", [nameof(GhostText)]);
    }
}
