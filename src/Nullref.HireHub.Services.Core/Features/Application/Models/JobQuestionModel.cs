namespace Nullref.HireHub.Services.Core.Features.Application.Models;

/// <summary>One screener question on a Job's public application form (TIER0-CHUNK7-SPEC.md §5) —
/// a JobCustomField joined to its CustomField's Name/Type, with IsRequired already resolved to
/// the effective value (IsRequiredOverride ?? CustomField.IsRequired).</summary>
public class JobQuestionModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid CustomFieldId { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public CustomFieldTypeConstants Type { get; set; }
    [Required]
    public int DisplayOrder { get; set; }
    [Required]
    public bool IsRequired { get; set; }

    /// <summary>The CustomField's GhostText, used as the input placeholder on the application form.</summary>
    public string? GhostText { get; set; }
}

/// <summary>Adds an existing tenant-wide CustomField as a screener question on a Job
/// (IJobQuestionService.Add). Authenticated, ManageJobs-gated.</summary>
public class AddJobQuestionModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid CustomFieldId { get; set; }

    public bool? IsRequiredOverride { get; set; }
}

/// <summary>Wraps Remove's JobCustomFieldId — the CommandQueryGenerator convention requires every
/// parameter after the first to be a model, never a bare value type.</summary>
public class RemoveJobQuestionModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid JobCustomFieldId { get; set; }
}

/// <summary>Wraps Reorder's ordered id list — same convention as RemoveJobQuestionModel above.</summary>
public class ReorderJobQuestionModel : AbstractValidatableModel, IModel
{
    public List<Guid> OrderedJobCustomFieldIds { get; set; } = [];
}
