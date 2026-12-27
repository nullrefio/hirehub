using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Assignment;

/// <summary>Chunk 64b: the pure rules of "clear to start": the look-ahead, the window edges, what counts as not clear and the queue's detail line.</summary>
public class ClearToStartRulesTests
{
    private static readonly DateOnly Today = new(2026, 10, 29);

    private static CredentialReadinessMissingModel Missing(string name, CredentialReadinessReasonConstants reason = CredentialReadinessReasonConstants.Missing)
        => new() { TypeId = Guid.NewGuid(), Name = name, Reason = reason };

    [Theory]
    [InlineData(1)]
    [InlineData(14)]
    [InlineData(60)]
    public void ValidateDays_AcceptsOneToSixty(int days) => Assert.Equal(days, ClearToStartRules.ValidateDays(days));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(61)]
    public void ValidateDays_OutsideTheRange_Is422InvalidDays(int days)
    {
        var ex = Assert.Throws<CodedUnprocessableException>(() => ClearToStartRules.ValidateDays(days));

        Assert.Equal("invalid_days", ex.Code);
    }

    [Fact]
    public void TheDefaultsAreFourteenDaysAndTwoHundredRows()
    {
        Assert.Equal(14, ClearToStartRules.DefaultDays);
        Assert.Equal(200, ClearToStartRules.MaxRows);
    }

    [Theory]
    [InlineData(-1, false)]  // already started
    [InlineData(0, false)]   // today is Active, not a start
    [InlineData(1, true)]
    [InlineData(14, true)]   // the last day of the look-ahead is in
    [InlineData(15, false)]
    public void IsInWindow_ExcludesTodayAndIncludesTheLastDay(int startOffset, bool expected)
        => Assert.Equal(expected, ClearToStartRules.IsInWindow(Today.AddDays(startOffset), Today, 14));

    [Theory]
    [InlineData(0, 0, false)]  // nothing required
    [InlineData(2, 2, false)]
    [InlineData(2, 1, true)]
    [InlineData(1, 0, true)]
    public void IsNotClear_NeedsARequirementThatIsNotMet(int required, int satisfied, bool expected)
        => Assert.Equal(expected, ClearToStartRules.IsNotClear(required, satisfied));

    [Fact]
    public void Detail_NamesTheFirstMissingItemAndHowManyMore()
    {
        Assert.Equal("Starts in 5 days; missing BLS (+1 more)", ClearToStartRules.Detail(5, [Missing("BLS"), Missing("ACLS")]));
        Assert.Equal("Starts in 5 days; missing BLS", ClearToStartRules.Detail(5, [Missing("BLS")]));
        Assert.Equal("Starts in 1 day; missing BLS", ClearToStartRules.Detail(1, [Missing("BLS")]));
        Assert.Equal("Starts in 3 days", ClearToStartRules.Detail(3, []));
    }

    [Theory]
    [InlineData(CredentialReadinessReasonConstants.Expired, "Starts in 2 days; BLS expired")]
    [InlineData(CredentialReadinessReasonConstants.Unverified, "Starts in 2 days; BLS not yet verified")]
    [InlineData(CredentialReadinessReasonConstants.ExpiresBeforeEnd, "Starts in 2 days; BLS expires before the end")]
    public void Detail_SaysWhyTheItemIsNotReady(CredentialReadinessReasonConstants reason, string expected)
        => Assert.Equal(expected, ClearToStartRules.Detail(2, [Missing("BLS", reason)]));
}
