using Nullref.Common.ModelBases.Exceptions;

namespace Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;

/// <summary>Rules for Company.BoardCardPills, the company's choice of which pills a board card shows (Chunk 52d): at most three, each a
/// known pill, none twice. Null (the default priority) is always valid; an empty list is normalised to null, meaning the same.</summary>
public static class BoardCardPillRules
{
    /// <summary>The same cap as the card itself (plan guardrail 5).</summary>
    public const int MaxPills = 3;

    /// <summary>The error text, or null when the layout is acceptable.</summary>
    public static string? Validate(IReadOnlyCollection<BoardCardPillConstants>? pills)
    {
        if (pills == null)
            return null;
        if (pills.Count > MaxPills)
            return $"At most {MaxPills} pills can be chosen.";
        if (pills.Any(x => !Enum.IsDefined(x)))
            return "BoardCardPills contains an unknown pill.";
        if (pills.Distinct().Count() != pills.Count)
            return "Each pill can be chosen only once.";
        return null;
    }

    /// <summary>The layout as it is stored: an empty list means "default priority" and is stored as null.</summary>
    public static List<BoardCardPillConstants>? ToStored(IReadOnlyCollection<BoardCardPillConstants>? pills)
        => pills == null || pills.Count == 0 ? null : pills.ToList();
}
