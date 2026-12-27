using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Submittal;

/// <summary>Chunk 58b: the pure "awaiting" rule behind the Submittals list, the client Summary, My Desk and the automation trigger (it moved here from the Summary rules in 57b).</summary>
public class SubmittalRulesTests
{
    private static readonly DateTime Now = new(2026, 9, 30, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(SubmittalStatusConstants.Sent, 48.0, false)]
    [InlineData(SubmittalStatusConstants.Sent, 48.01, true)]
    [InlineData(SubmittalStatusConstants.ClientReviewing, 100, true)]
    [InlineData(SubmittalStatusConstants.Sent, 1, false)]
    [InlineData(SubmittalStatusConstants.InterviewRequested, 500, false)]
    [InlineData(SubmittalStatusConstants.Declined, 500, false)]
    [InlineData(SubmittalStatusConstants.Withdrawn, 500, false)]
    [InlineData(SubmittalStatusConstants.Accepted, 500, false)]
    public void IsNoReply_NeedsAWaitingStatusAndMoreThanTheDefaultFortyEightHours(SubmittalStatusConstants status, double hoursAgo, bool expected)
        => Assert.Equal(expected, SubmittalRules.IsNoReply(status, Now.AddHours(-hoursAgo), Now));

    [Theory]
    [InlineData(24, 24.0, false)]
    [InlineData(24, 25, true)]
    [InlineData(1, 1.5, true)]
    [InlineData(720, 719, false)]
    [InlineData(720, 721, true)]
    public void IsNoReply_UsesTheCompanysHours(int hours, double hoursAgo, bool expected)
        => Assert.Equal(expected, SubmittalRules.IsNoReply(SubmittalStatusConstants.Sent, Now.AddHours(-hoursAgo), Now, hours));

    [Fact]
    public void DefaultFeedbackHours_IsFortyEight()
        => Assert.Equal(48, SubmittalRules.DefaultFeedbackHours);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(23.9, 0)]
    [InlineData(24, 1)]
    [InlineData(71.9, 2)]
    [InlineData(72, 3)]
    [InlineData(-5, 0)]
    public void DaysWaiting_IsWholeDays_AndNeverNegative(double hoursAgo, int expected)
        => Assert.Equal(expected, SubmittalRules.DaysWaiting(Now.AddHours(-hoursAgo), Now));
}
