namespace Nullref.HireHub.Services.Core.Features.Scorecard.Models;

public class ScorecardModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid JobId { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    public List<ScorecardCategoryModel> Categories { get; set; } = [];
}

public class SaveScorecardModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Name))
            yield return new ValidationResult("Name is required.", [nameof(Name)]);
        else if (Name.Length > TenantDataContext.Entity.Scorecard.MaxLengthValues.Name)
            yield return new ValidationResult($"Name must be {TenantDataContext.Entity.Scorecard.MaxLengthValues.Name} characters or fewer.", [nameof(Name)]);
    }
}

public class ScorecardCategoryModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid ScorecardId { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public int DisplayOrder { get; set; }
    public List<ScorecardAttributeModel> Attributes { get; set; } = [];
}

/// <summary>Max 4 per Scorecard (TIER0-CHUNK11-SPEC.md §0 Decision 4) — the count itself needs
/// TenantContext access, so the cap is enforced in ScorecardService.AddCategory, not here; this
/// model's own Validate() only checks its own field shape.</summary>
public class SaveScorecardCategoryModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public int DisplayOrder { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Name))
            yield return new ValidationResult("Name is required.", [nameof(Name)]);
        else if (Name.Length > TenantDataContext.Entity.ScorecardCategory.MaxLengthValues.Name)
            yield return new ValidationResult($"Name must be {TenantDataContext.Entity.ScorecardCategory.MaxLengthValues.Name} characters or fewer.", [nameof(Name)]);
    }
}

public class ScorecardAttributeModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid ScorecardCategoryId { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public int DisplayOrder { get; set; }
}

/// <summary>Max 6 per category (TIER0-CHUNK11-SPEC.md §0 Decision 4) — enforced in
/// ScorecardService.AddAttribute, same reasoning as SaveScorecardCategoryModel above.</summary>
public class SaveScorecardAttributeModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public int DisplayOrder { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Name))
            yield return new ValidationResult("Name is required.", [nameof(Name)]);
        else if (Name.Length > TenantDataContext.Entity.ScorecardAttribute.MaxLengthValues.Name)
            yield return new ValidationResult($"Name must be {TenantDataContext.Entity.ScorecardAttribute.MaxLengthValues.Name} characters or fewer.", [nameof(Name)]);
    }
}

public class InterviewKitModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid InterviewPanelId { get; set; }
    public string? Name { get; set; }
    public List<Guid> FocusAttributeIds { get; set; } = [];
    public List<CustomQuestionModel> CustomQuestions { get; set; } = [];
}

public class SaveInterviewKitModel : AbstractValidatableModel, IModel
{
    public const int MaxFocusAttributes = 6;

    public string? Name { get; set; }
    public List<Guid> FocusAttributeIds { get; set; } = [];
    public List<SaveCustomQuestionModel> CustomQuestions { get; set; } = [];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        // TIER0-CHUNK11-SPEC.md §0 Decision 4: max 6 focus attributes per InterviewKit.
        if (FocusAttributeIds.Count > MaxFocusAttributes)
            yield return new ValidationResult($"FocusAttributeIds must contain {MaxFocusAttributes} or fewer entries.", [nameof(FocusAttributeIds)]);

        if (FocusAttributeIds.Distinct().Count() != FocusAttributeIds.Count)
            yield return new ValidationResult("FocusAttributeIds must not contain duplicates.", [nameof(FocusAttributeIds)]);

        // Membership (every id actually belongs to the job's Scorecard) needs TenantContext
        // access, checked at the service layer (InterviewKitService.Create/Update).
    }
}

public class CustomQuestionModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid InterviewKitId { get; set; }
    [Required]
    public string Text { get; set; } = string.Empty;
    public Guid? ScorecardAttributeId { get; set; }
}

public class SaveCustomQuestionModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Text { get; set; } = string.Empty;

    /// <summary>Optional (TIER0-CHUNK11-SPEC.md §0 Decision 10) — null for a purely free-form
    /// question.</summary>
    public Guid? ScorecardAttributeId { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Text))
            yield return new ValidationResult("Text is required.", [nameof(Text)]);
    }
}

/// <summary>Wraps GetAttributeCoverage's optional exclude-id parameter — the
/// CommandQueryGenerator convention requires every parameter after the first to be a model, never
/// a bare value type.</summary>
public class GetAttributeCoverageInterviewKitModel : AbstractValidatableModel, IModel
{
    public Guid? ExcludeInterviewKitId { get; set; }
}

/// <summary>TIER0-CHUNK11-SPEC.md §0 Decision 5's coverage-count read — informational only, never
/// a hard validation gate.</summary>
public class ScorecardAttributeCoverageModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid ScorecardAttributeId { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public int CoverageCount { get; set; }
}

public class ScorecardSubmissionModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid InterviewKitId { get; set; }
    [Required]
    public Guid InterviewerUserId { get; set; }
    [Required]
    public ScorecardSubmissionStatusConstants Status { get; set; }
    public ScorecardRatingConstants? OverallRecommendation { get; set; }
    public string? GeneralNotes { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public List<ScorecardSubmissionRatingModel> Ratings { get; set; } = [];
    public List<ScorecardSubmissionAnswerModel> Answers { get; set; } = [];
}

/// <summary>Used by both Create and Update while Status == Draft (TIER0-CHUNK11-SPEC.md §6) —
/// there is no separate Create/Update model since both write the same fields on the same
/// upsert-shaped CreateOrUpdateMine call. OverallRecommendation is nullable here — an incomplete
/// Draft need not have picked one yet; SubmitMine is the action that requires it be set.</summary>
public class SaveScorecardSubmissionModel : AbstractValidatableModel, IModel
{
    public ScorecardRatingConstants? OverallRecommendation { get; set; }
    public string? GeneralNotes { get; set; }
    public List<ScorecardSubmissionRatingModel> Ratings { get; set; } = [];
    public List<ScorecardSubmissionAnswerModel> Answers { get; set; } = [];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (Ratings.Select(x => x.ScorecardAttributeId).Distinct().Count() != Ratings.Count)
            yield return new ValidationResult("Ratings must not contain duplicate ScorecardAttributeIds.", [nameof(Ratings)]);

        if (Answers.Select(x => x.CustomQuestionId).Distinct().Count() != Answers.Count)
            yield return new ValidationResult("Answers must not contain duplicate CustomQuestionIds.", [nameof(Answers)]);

        // Every ScorecardAttributeId/CustomQuestionId referenced actually belongs to the kit
        // (TIER0-CHUNK11-SPEC.md §5) needs TenantContext access, checked at the service layer
        // (ScorecardSubmissionService.CreateOrUpdateMine).
    }
}

public class ScorecardSubmissionRatingModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid ScorecardAttributeId { get; set; }
    [Required]
    public ScorecardRatingConstants Rating { get; set; }
}

public class ScorecardSubmissionAnswerModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid CustomQuestionId { get; set; }
    [Required]
    public string AnswerText { get; set; } = string.Empty;
}
