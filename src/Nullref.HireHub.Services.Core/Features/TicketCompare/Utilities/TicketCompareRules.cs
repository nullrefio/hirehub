using Nullref.HireHub.Services.Core.Features.TicketCompare.Models;

namespace Nullref.HireHub.Services.Core.Features.TicketCompare.Utilities;

/// <summary>The pure rules of the candidate comparison (Chunk 63f): how many tickets, how a rating becomes a number, and the averages.</summary>
public static class TicketCompareRules
{
    public const int MinTickets = 2;
    public const int MaxTickets = 4;

    /// <summary>The ratings are 1 (Strong No) to 4 (Strong Yes).</summary>
    public const int ScaleMax = 4;

    public static int Score(ScorecardRatingConstants rating) => (int)rating + 1;

    /// <summary>The mean of the ratings on the 1 to 4 scale, two decimals; null for none.</summary>
    public static decimal? Average(IReadOnlyCollection<ScorecardRatingConstants> ratings)
        => ratings.Count == 0 ? null : Math.Round((decimal)ratings.Sum(Score) / ratings.Count, 2, MidpointRounding.AwayFromZero);

    /// <summary>"3.5 of 4 (2 ratings)" for a screen reader and the table; "No ratings" for none.</summary>
    public static string AverageText(decimal? average, int ratings)
        => average == null ? "No ratings" : $"{average.Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} of {ScaleMax} ({ratings} {(ratings == 1 ? "rating" : "ratings")})";

    public static TicketCompareAverageModel AverageOf(Guid attributeId, IReadOnlyCollection<ScorecardRatingConstants> ratings)
        => new() { AttributeId = attributeId, Average = Average(ratings), Ratings = ratings.Count };

    public static bool IsYes(ScorecardRatingConstants? rating) => rating is ScorecardRatingConstants.Yes or ScorecardRatingConstants.StrongYes;

    public static bool IsNo(ScorecardRatingConstants? rating) => rating is ScorecardRatingConstants.No or ScorecardRatingConstants.StrongNo;
}
