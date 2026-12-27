namespace Nullref.HireHub.Services.Core.Features.Assignment.Models;

/// <summary>One reason for calling a placement off (Chunk 67a). <see cref="DefaultCancelledBy"/> only pre-selects "who" in the end and cancel dialogs.</summary>
public class AssignmentCancellationReasonModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    public AssignmentCancelledByConstants? DefaultCancelledBy { get; set; }

    [Required]
    public bool IsActive { get; set; }

    [Required]
    public int SortOrder { get; set; }
}

/// <summary>The body of <c>POST assignment-cancellation-reasons</c> and <c>PUT assignment-cancellation-reasons/{id}</c>: the name (1 to 200 characters, trimmed), the party that usually calls it off, whether it can still be picked and its place in the list (0 to 999).</summary>
public class SaveAssignmentCancellationReasonModel : AbstractValidatableModel, IModel
{
    public const int MaxSortOrder = 999;

    [Required]
    public string Name { get; set; } = string.Empty;

    public AssignmentCancelledByConstants? DefaultCancelledBy { get; set; }

    [Required]
    public bool IsActive { get; set; } = true;

    [Required]
    public int SortOrder { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        var length = Name?.Trim().Length ?? 0;
        if (length < 1 || length > TenantDataContext.Entity.AssignmentCancellationReason.MaxLengthValues.Name)
            yield return new ValidationResult($"The name must be 1 to {TenantDataContext.Entity.AssignmentCancellationReason.MaxLengthValues.Name} characters.", [nameof(Name)]);

        if (SortOrder < 0 || SortOrder > MaxSortOrder)
            yield return new ValidationResult($"The sort order must be between 0 and {MaxSortOrder}.", [nameof(SortOrder)]);
    }
}
