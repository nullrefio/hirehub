using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Utilities;

namespace Nullref.HireHub.Services.Core.Features.RecruiterTarget.Models;

/// <summary>One target row as the Targets admin page shows it (Chunk 62b). Response-only.</summary>
public class RecruiterTargetModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    /// <summary>The recruiter the target is for; null is the team default.</summary>
    public Guid? UserId { get; set; }

    /// <summary>The recruiter's name; null for the team default.</summary>
    public string? UserName { get; set; }

    [Required]
    public RecruiterTargetMetricConstants Metric { get; set; }

    /// <summary>A count (or money, for Spread) for a Monday-to-Sunday week. 0 means no target from <see cref="EffectiveFrom"/>.</summary>
    [Required]
    public decimal PerWeek { get; set; }

    [Required]
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>In force, upcoming or replaced, judged on today's date (UTC) among the rows for the same person and metric.</summary>
    [Required]
    public RecruiterTargetStatusConstants Status { get; set; }
}

/// <summary>The body of <c>POST recruiter-targets</c>: a new target row. A second row for the same person, metric and date is a 409 <c>target_exists</c>; edit that one instead.</summary>
public class SaveRecruiterTargetModel : AbstractValidatableModel, IModel
{
    /// <summary>The recruiter, or null for the team default.</summary>
    public Guid? UserId { get; set; }

    [Required]
    public RecruiterTargetMetricConstants Metric { get; set; }

    /// <summary>0 to 10,000 for a count, 0 to 10,000,000 for Spread; two decimals are kept. 0 means no target from the date.</summary>
    [Required]
    public decimal PerWeek { get; set; }

    [Required]
    public DateOnly EffectiveFrom { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (!Enum.IsDefined(Metric))
            yield return new ValidationResult("That is not a target metric.", [nameof(Metric)]);
        else
        {
            foreach (var result in RecruiterTargetModelChecks.Check(Metric, PerWeek, EffectiveFrom))
                yield return result;
        }
    }
}

/// <summary>The body of <c>PUT recruiter-targets/{id}</c>: the amount and the first day. The person and the metric of a row never change (add a new row instead).</summary>
public class UpdateRecruiterTargetModel : AbstractValidatableModel, IModel
{
    [Required]
    public decimal PerWeek { get; set; }

    [Required]
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>The range of the amount depends on the row's metric, which the model does not carry: the service checks it with <see cref="RecruiterTargetModelChecks"/> after loading the row.</summary>
    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => base.Validate(validationContext);
}

internal static class RecruiterTargetModelChecks
{
    public static IEnumerable<ValidationResult> Check(RecruiterTargetMetricConstants metric, decimal perWeek, DateOnly effectiveFrom)
    {
        var max = RecruiterTargetRules.Max(metric);
        if (perWeek < 0 || perWeek > max)
            yield return new ValidationResult($"The target must be between 0 and {max:N0} a week.", [nameof(SaveRecruiterTargetModel.PerWeek)]);

        if (effectiveFrom < RecruiterTargetRules.EarliestDate || effectiveFrom > RecruiterTargetRules.LatestDate)
            yield return new ValidationResult("Pick a date between 2000 and 2100.", [nameof(SaveRecruiterTargetModel.EffectiveFrom)]);
    }
}
