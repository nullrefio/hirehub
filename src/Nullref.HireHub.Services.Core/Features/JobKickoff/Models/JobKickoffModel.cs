namespace Nullref.HireHub.Services.Core.Features.JobKickoff.Models;

/// <summary>TIER0-CHUNK19-SPEC.md §0 Decision 3 — the three fixed HM/Recruiter/Coordinator
/// sign-off column-pairs, plus the computed IsFullySignedOff (all three ...ApprovedAt non-null),
/// same "computed on the model, not stored" shape as the entity itself.</summary>
public class JobKickoffModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid JobId { get; set; }
    [Required]
    public string Objectives { get; set; } = string.Empty;
    [Required]
    public string Qualifications { get; set; } = string.Empty;

    public DateTime? HiringManagerApprovedAt { get; set; }
    public Guid? HiringManagerApprovedByUserId { get; set; }
    public DateTime? RecruiterApprovedAt { get; set; }
    public Guid? RecruiterApprovedByUserId { get; set; }
    public DateTime? CoordinatorApprovedAt { get; set; }
    public Guid? CoordinatorApprovedByUserId { get; set; }

    [Required]
    public bool IsFullySignedOff =>
        HiringManagerApprovedAt.HasValue && RecruiterApprovedAt.HasValue && CoordinatorApprovedAt.HasValue;
}

/// <summary>TIER0-CHUNK19-SPEC.md §0 Decision 9 — both fields required non-empty on Create/Update,
/// the same shape SaveScorecardModel.Name already uses for its own required-string check.</summary>
public class SaveJobKickoffModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Objectives { get; set; } = string.Empty;
    [Required]
    public string Qualifications { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Objectives))
            yield return new ValidationResult("Objectives is required.", [nameof(Objectives)]);
        if (string.IsNullOrWhiteSpace(Qualifications))
            yield return new ValidationResult("Qualifications is required.", [nameof(Qualifications)]);
    }
}
