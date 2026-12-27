using Nullref.HireHub.Services.Core.Features.SourceSpend.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.SourceSpend.Models;

/// <summary>One month of one source in the spend grid (Chunk 69). <see cref="Id"/>, <see cref="Amount"/>, <see cref="Currency"/> and <see cref="Note"/> are null for a month with no spend entered: that is "no spend", never a zero.</summary>
public class SourceSpendCellModel : AbstractValidatableModel, IModel
{
    public Guid? Id { get; set; }

    /// <summary>The first day of the month.</summary>
    [Required]
    public DateOnly Month { get; set; }

    public decimal? Amount { get; set; }

    /// <summary>Three upper-case letters.</summary>
    public string? Currency { get; set; }

    public string? Note { get; set; }
}

/// <summary>One row of the spend grid: an application source and its months.</summary>
public class SourceSpendSourceModel : AbstractValidatableModel, IModel
{
    /// <summary>What the Source yield report groups on: <c>client:{id}</c> for an integration client, <c>source:{lower-case text}</c> otherwise.</summary>
    [Required]
    public string SourceKey { get; set; } = string.Empty;

    /// <summary>The integration client's name, else the source text (the alphabetically first spelling when several differ only in case).</summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public bool IsIntegrationClient { get; set; }

    public Guid? IntegrationClientId { get; set; }

    /// <summary>One cell per month of the grid, in order.</summary>
    [Required]
    public List<SourceSpendCellModel> Cells { get; set; } = [];

    /// <summary>The sum of the cells in the window; null when none has an amount, or when their currencies differ (never summed).</summary>
    public decimal? Total { get; set; }
}

/// <summary>The month by source grid of <c>GET source-spend</c> (Chunk 69): every integration client, every text source seen on tickets in the last 24 months, and every source that already has spend. Never the manual label.</summary>
public class SourceSpendGridModel : AbstractValidatableModel, IModel
{
    /// <summary>The first day of the first month.</summary>
    [Required]
    public DateOnly From { get; set; }

    /// <summary>The first day of the last month.</summary>
    [Required]
    public DateOnly To { get; set; }

    [Required]
    public List<DateOnly> Months { get; set; } = [];

    /// <summary>The currency most of the entered spend is in, else USD: what the page offers for a new cell.</summary>
    [Required]
    public string DefaultCurrency { get; set; } = "USD";

    [Required]
    public List<SourceSpendSourceModel> Sources { get; set; } = [];
}

/// <summary>
/// The body of <c>PUT source-spend</c>: one cell of the grid. Give <see cref="Source"/> (text) or <see cref="IntegrationClientId"/>, not both and not neither. <see cref="Amount"/> null clears the cell (the row is deleted).
/// The source key is never supplied: the service computes it.
/// </summary>
public class SaveSourceSpendModel : AbstractValidatableModel, IModel
{
    /// <summary>A source as it appears on tickets ("Indeed", "Referral"), 1 to 100 characters, not the manual label. Leave empty for an integration client.</summary>
    [MaxLength(TenantEntity.SourceSpend.MaxLengthValues.Source)]
    public string? Source { get; set; }

    /// <summary>An integration client (a job board that sends applications through the Integration API). Leave empty for a text source.</summary>
    public Guid? IntegrationClientId { get; set; }

    /// <summary>The first day of the month.</summary>
    [Required]
    public DateOnly Month { get; set; }

    /// <summary>0 to 10,000,000 with at most two decimals; null clears the cell.</summary>
    public decimal? Amount { get; set; }

    /// <summary>Exactly three letters (upper-cased by the service).</summary>
    [Required]
    [MaxLength(TenantEntity.SourceSpend.MaxLengthValues.Currency)]
    public string Currency { get; set; } = "USD";

    [MaxLength(TenantEntity.SourceSpend.MaxLengthValues.Note)]
    public string? Note { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        var hasSource = !string.IsNullOrWhiteSpace(Source);
        if (hasSource == (IntegrationClientId != null))
            yield return new ValidationResult("Give a source or an integration client, not both.", [nameof(Source)]);
        else if (hasSource)
        {
            var text = Source!.Trim();
            if (text.Length > TenantEntity.SourceSpend.MaxLengthValues.Source)
                yield return new ValidationResult($"A source can be at most {TenantEntity.SourceSpend.MaxLengthValues.Source} characters.", [nameof(Source)]);
            else if (SourceSpendRules.IsManual(text))
                yield return new ValidationResult("Spend cannot be entered for tickets recruiters added by hand.", [nameof(Source)]);
        }

        if (Month.Day != 1)
            yield return new ValidationResult("The month must be the first day of a month.", [nameof(Month)]);
        else if (Month < SourceSpendRules.EarliestMonth || Month > SourceSpendRules.LatestMonth)
            yield return new ValidationResult("Pick a month between 2000 and 2100.", [nameof(Month)]);

        if (Amount is { } amount && !SourceSpendRules.IsValidAmount(amount))
            yield return new ValidationResult($"The amount must be between 0 and {SourceSpendRules.MaxAmount:N0}, with at most two decimals.", [nameof(Amount)]);

        if (Currency is not { Length: 3 } || !Currency.All(char.IsAsciiLetter))
            yield return new ValidationResult("The currency must be three letters, such as USD.", [nameof(Currency)]);
    }
}
