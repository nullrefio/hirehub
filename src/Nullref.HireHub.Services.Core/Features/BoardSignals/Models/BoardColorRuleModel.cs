using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;

namespace Nullref.HireHub.Services.Core.Features.BoardSignals.Models;

/// <summary>One company colour rule (Chunk 52d): cards that match the saved view get the colour. Rules are tried in Ordinal order.</summary>
public class BoardColorRuleModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public Guid SavedViewId { get; set; }

    /// <summary>The saved view's current name, so the legend and the admin list can say what the colour means.</summary>
    [Required]
    public string SavedViewName { get; set; } = string.Empty;

    /// <summary>A palette key (violet, cyan, blue, slate, amber, teal, rose, green).</summary>
    [Required]
    public string ColorKey { get; set; } = string.Empty;

    /// <summary>0-based evaluation order; the first matching rule wins.</summary>
    [Required]
    public int Ordinal { get; set; }
}

/// <summary>Create and update body of a colour rule. The saved view must be shared with the whole company (ShareScope Tenant), and the colour
/// must be a palette key.</summary>
public class SaveBoardColorRuleModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid SavedViewId { get; set; }

    [Required]
    public string ColorKey { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (SavedViewId == Guid.Empty)
            yield return new ValidationResult("SavedViewId is required.", [nameof(SavedViewId)]);

        if (BoardColorPalette.Normalize(ColorKey) == null)
            yield return new ValidationResult($"ColorKey must be one of: {BoardColorPalette.ValidKeysText}.", [nameof(ColorKey)]);
    }
}

/// <summary>The complete new order: every existing rule id exactly once, first = highest priority.</summary>
public class ReorderBoardColorRulesModel : AbstractValidatableModel, IModel
{
    [Required]
    public List<Guid> RuleIds { get; set; } = [];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (RuleIds.Distinct().Count() != RuleIds.Count)
            yield return new ValidationResult("RuleIds must not repeat a rule.", [nameof(RuleIds)]);
    }
}

/// <summary>What the board needs to colour and lay out its cards (GET board/color-settings, readable by anyone who can see the board): the
/// company's default colour mode, its pill layout and its colour rules with the saved-view names.</summary>
public class BoardColorSettingsModel : AbstractValidatableModel, IModel
{
    [Required]
    public BoardCardColorModeConstants ColorMode { get; set; } = BoardCardColorModeConstants.StageTime;

    /// <summary>The chosen pills in the chosen order (at most 3), or null for the default priority.</summary>
    public List<BoardCardPillConstants>? Pills { get; set; }

    [Required]
    public List<BoardColorRuleModel> Rules { get; set; } = [];
}
