using System.Text.RegularExpressions;

namespace Nullref.HireHub.Services.Core.Features.IntegrationClient.Models;

/// <summary>One API token of an integration client, as the Integrations admin page lists it. Same
/// no-secret rule as ApiTokenModel: neither the token nor its hash ever appears.</summary>
public class IntegrationClientTokenModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    /// <summary>Null = the token never expires.</summary>
    public DateTime? ExpiresAt { get; set; }
    public DateTime? LastUsedAt { get; set; }
    [Required]
    public bool IsExpired { get; set; }
}

/// <summary>An integration client with its display-ready defaults and its tokens (Chunk 46b).</summary>
/// <summary>One line of a client's role mapping (M20): its own role key and the HireHub role that key grants. Never a role with administrative permissions.</summary>
public class IntegrationClientUserRoleModel : AbstractValidatableModel, IModel
{
    [Required]
    public string ExternalRole { get; set; } = string.Empty;
    [Required]
    public Guid RoleId { get; set; }
    /// <summary>Filled on reads.</summary>
    public string? RoleName { get; set; }
}

public class IntegrationClientModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    /// <summary>Immutable after creation.</summary>
    [Required]
    public string Slug { get; set; } = string.Empty;
    [Required]
    public string SourceLabel { get; set; } = string.Empty;
    [Required]
    public bool IsActive { get; set; }
    public Guid? DefaultPipelineId { get; set; }
    public string? DefaultPipelineName { get; set; }
    public Guid? DefaultRecruiterUserId { get; set; }
    public string? DefaultRecruiterName { get; set; }
    public string? Description { get; set; }
    /// <summary>Opt-in to read /postings (every public job); default off.</summary>
    [Required]
    public bool CanReadPostings { get; set; }
    /// <summary>M20: may the client push and manage its staff users through <c>/users</c>.</summary>
    [Required]
    public bool CanManageUsers { get; set; }
    /// <summary>M20: a user the client creates is emailed a set-password link.</summary>
    [Required]
    public bool SendUserInvites { get; set; }
    /// <summary>M20: a pushed user whose email already belongs to an unlinked HireHub user is linked instead of refused.</summary>
    [Required]
    public bool LinkExistingUsers { get; set; }
    /// <summary>M20: the role a pushed user gets when the push names none; null means the built-in Manager role.</summary>
    public Guid? DefaultUserRoleId { get; set; }
    public string? DefaultUserRoleName { get; set; }
    /// <summary>M20: which HireHub role each of the client's role keys grants.</summary>
    public List<IntegrationClientUserRoleModel> UserRoleMapping { get; set; } = [];
    [Required]
    public DateTime CreatedAt { get; set; }
    /// <summary>The latest LastUsedAt across the client's tokens (Admin DB). LastUsedAt is written at most
    /// once per token-cache TTL, so this is "used within roughly the last five minutes", not exact.</summary>
    public DateTime? LastSeenAt { get; set; }
    public List<IntegrationClientTokenModel> Tokens { get; set; } = [];
}

/// <summary>Shared field rules of the create and update models. Trimming happens in the service, so
/// the length rules are checked against the trimmed text.</summary>
public abstract class IntegrationClientFieldsModel : AbstractValidatableModel
{
    public const int NameMaxLength = DataStorage.TenantDataContext.Entity.IntegrationClient.MaxLengthValues.Name;
    public const int SourceLabelMaxLength = DataStorage.TenantDataContext.Entity.IntegrationClient.MaxLengthValues.SourceLabel;
    public const int DescriptionMaxLength = DataStorage.TenantDataContext.Entity.IntegrationClient.MaxLengthValues.Description;
    public const int MaxRoleMappings = 50;

    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public string SourceLabel { get; set; } = string.Empty;
    public Guid? DefaultPipelineId { get; set; }
    public Guid? DefaultRecruiterUserId { get; set; }
    public string? Description { get; set; }

    /// <summary>Opt-in per client (owner decision 2026-09-29): when true the client may read /postings (every publicly
    /// visible job) and their questions. Default off.</summary>
    [Required]
    public bool CanReadPostings { get; set; }

    /// <summary>M20. Omitted means unchanged (false for a new client).</summary>
    public bool? CanManageUsers { get; set; }
    /// <summary>M20. Omitted means unchanged (true for a new client).</summary>
    public bool? SendUserInvites { get; set; }
    /// <summary>M20. Omitted means unchanged (false for a new client).</summary>
    public bool? LinkExistingUsers { get; set; }
    /// <summary>M20. Omitted means unchanged; an empty id is refused.</summary>
    public Guid? DefaultUserRoleId { get; set; }
    /// <summary>M20. True clears the default role (the built-in Manager role applies again). Needed because an omitted id means unchanged.</summary>
    public bool ClearDefaultUserRole { get; set; }
    /// <summary>M20. Omitted means unchanged; a list (even an empty one) replaces the whole mapping.</summary>
    public List<IntegrationClientUserRoleModel>? UserRoleMapping { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // [Required] (base) already reports a missing/whitespace-only Name and SourceLabel.
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if ((Name?.Trim().Length ?? 0) > NameMaxLength)
            yield return new ValidationResult($"Name must be {NameMaxLength} characters or fewer.", [nameof(Name)]);

        if ((SourceLabel?.Trim().Length ?? 0) > SourceLabelMaxLength)
            yield return new ValidationResult($"Source label must be {SourceLabelMaxLength} characters or fewer.", [nameof(SourceLabel)]);

        if (Description != null && Description.Trim().Length > DescriptionMaxLength)
            yield return new ValidationResult($"Description must be {DescriptionMaxLength} characters or fewer.", [nameof(Description)]);

        if (DefaultPipelineId == Guid.Empty)
            yield return new ValidationResult("Default pipeline must be a valid id or omitted.", [nameof(DefaultPipelineId)]);

        if (DefaultRecruiterUserId == Guid.Empty)
            yield return new ValidationResult("Default recruiter must be a valid id or omitted.", [nameof(DefaultRecruiterUserId)]);

        if (DefaultUserRoleId == Guid.Empty)
            yield return new ValidationResult("Default user role must be a valid id or omitted.", [nameof(DefaultUserRoleId)]);

        if (UserRoleMapping != null)
        {
            if (UserRoleMapping.Count > MaxRoleMappings)
                yield return new ValidationResult($"The role mapping may hold at most {MaxRoleMappings} entries.", [nameof(UserRoleMapping)]);

            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in UserRoleMapping)
            {
                var key = entry?.ExternalRole?.Trim() ?? string.Empty;
                if (key.Length == 0 || key.Length > DataStorage.TenantDataContext.Entity.IntegrationClientUserRole.MaxExternalRoleLength)
                    yield return new ValidationResult($"Every external role key must be 1 to {DataStorage.TenantDataContext.Entity.IntegrationClientUserRole.MaxExternalRoleLength} characters.", [nameof(UserRoleMapping)]);
                else if (!keys.Add(key))
                    yield return new ValidationResult($"The external role '{key}' is mapped twice.", [nameof(UserRoleMapping)]);
                else if (entry!.RoleId == Guid.Empty)
                    yield return new ValidationResult($"The external role '{key}' needs a HireHub role.", [nameof(UserRoleMapping)]);
            }
        }
    }
}

/// <summary>Creates a client. The slug is chosen here and can never be changed afterwards, because
/// boards may key off it: lower-case letters and digits in groups separated by single hyphens.</summary>
public class CreateIntegrationClientModel : IntegrationClientFieldsModel, IModel
{
    public const int SlugMaxLength = DataStorage.TenantDataContext.Entity.IntegrationClient.MaxLengthValues.Slug;

    public static readonly Regex SlugPattern = new("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    [Required]
    public string Slug { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        var slug = Slug?.Trim() ?? string.Empty;
        if (slug.Length > SlugMaxLength)
            yield return new ValidationResult($"Slug must be {SlugMaxLength} characters or fewer.", [nameof(Slug)]);
        else if (slug.Length > 0 && !SlugPattern.IsMatch(slug))
            yield return new ValidationResult("Slug may only contain lower-case letters, digits and single hyphens between them (for example 'northwind-therapy').", [nameof(Slug)]);
    }
}

/// <summary>Updates a client. There is deliberately no Slug here: it is immutable after creation.</summary>
public class UpdateIntegrationClientModel : IntegrationClientFieldsModel, IModel
{
}
