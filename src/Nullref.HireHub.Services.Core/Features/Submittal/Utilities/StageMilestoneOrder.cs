namespace Nullref.HireHub.Services.Core.Features.Submittal.Utilities;

/// <summary>
/// The position of a milestone in the funnel (Chunk 58a). <see cref="StageMilestoneConstants.ClientSubmitted"/> has the integer 10 (integers are never reused) but belongs between Assessment and Interview,
/// so any "is this milestone at or after that one" question uses <see cref="Of"/> and never compares the enum integers. Archived stays last, as before; Hired and Archived keep their relative order.
/// </summary>
public static class StageMilestoneOrder
{
    public static int Of(StageMilestoneConstants milestone) => milestone switch
    {
        StageMilestoneConstants.Sourced => 0,
        StageMilestoneConstants.Applied => 10,
        StageMilestoneConstants.ApplicationReview => 20,
        StageMilestoneConstants.Screen => 30,
        StageMilestoneConstants.Assessment => 40,
        StageMilestoneConstants.ClientSubmitted => 45,
        StageMilestoneConstants.Interview => 50,
        StageMilestoneConstants.Onsite => 60,
        StageMilestoneConstants.Offer => 70,
        StageMilestoneConstants.Hired => 80,
        StageMilestoneConstants.Archived => 90,
        _ => int.MaxValue,
    };

    /// <summary>True when <paramref name="milestone"/> is at or after <paramref name="other"/> in the funnel.</summary>
    public static bool AtOrAfter(StageMilestoneConstants milestone, StageMilestoneConstants other) => Of(milestone) >= Of(other);

    /// <summary>True when <paramref name="milestone"/> is strictly before <paramref name="other"/> in the funnel.</summary>
    public static bool Before(StageMilestoneConstants milestone, StageMilestoneConstants other) => Of(milestone) < Of(other);
}
