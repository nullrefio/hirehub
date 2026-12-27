using Nullref.HireHub.Services.Core.Features.Wallboard.Models;

namespace Nullref.HireHub.Services.Core.Features.Wallboard.Utilities;

/// <summary>The pure parts of the wallboard (Chunk 63e): who is credited, the ranking, and how a name is shortened for a screen on a wall.</summary>
public static class WallboardRules
{
    /// <summary>The recruiter an application is credited to: the one it is assigned to, otherwise the recruiter of its job; null when neither is set.</summary>
    public static Guid? CreditedTo(Guid? assignedToUserId, Guid? jobRecruiterUserId) => assignedToUserId ?? jobRecruiterUserId;

    /// <summary>"Maria S." from "Maria" and "Santos"; just the first name when there is no last name; empty when there is neither.</summary>
    public static string ShortName(string? firstName, string? lastName)
    {
        var first = (firstName ?? string.Empty).Trim();
        var last = (lastName ?? string.Empty).Trim();
        if (last.Length == 0)
            return first;
        return first.Length == 0 ? last : $"{first} {char.ToUpperInvariant(last[0])}.";
    }

    /// <summary>Ranks the rows by starts, then submittals, then interviews, then offers (all descending), then name. People level on starts and submittals share a rank (1, 1, 3). Only the first <paramref name="take"/> are returned.</summary>
    public static List<WallboardLeaderModel> Rank(IEnumerable<WallboardLeaderModel> rows, int take)
    {
        var ordered = rows
            .OrderByDescending(x => x.Starts).ThenByDescending(x => x.Submittals).ThenByDescending(x => x.Interviews).ThenByDescending(x => x.Offers)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        for (var i = 0; i < ordered.Count; i++)
        {
            var tied = i > 0 && ordered[i].Starts == ordered[i - 1].Starts && ordered[i].Submittals == ordered[i - 1].Submittals;
            ordered[i].Rank = tied ? ordered[i - 1].Rank : i + 1;
        }

        return ordered.Take(take).ToList();
    }
}
