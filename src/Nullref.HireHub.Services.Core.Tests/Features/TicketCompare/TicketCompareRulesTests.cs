using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Services.Core.Features.TicketCompare.Models;
using Nullref.HireHub.Services.Core.Features.TicketCompare.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.TicketCompare;

/// <summary>Chunk 63f: the pure compare rules (rating scale, averages, the words) and the query's own validation (two to four different tickets).</summary>
public class TicketCompareRulesTests
{
    [Theory]
    [InlineData(ScorecardRatingConstants.StrongNo, 1)]
    [InlineData(ScorecardRatingConstants.No, 2)]
    [InlineData(ScorecardRatingConstants.Yes, 3)]
    [InlineData(ScorecardRatingConstants.StrongYes, 4)]
    public void Score_RunsFromOneToFour(ScorecardRatingConstants rating, int expected) => Assert.Equal(expected, TicketCompareRules.Score(rating));

    [Fact]
    public void Average_IsTheMeanOnTheOneToFourScale_RoundedToTwoDecimals()
    {
        Assert.Null(TicketCompareRules.Average([]));
        Assert.Equal(3m, TicketCompareRules.Average([ScorecardRatingConstants.Yes]));
        Assert.Equal(3.5m, TicketCompareRules.Average([ScorecardRatingConstants.Yes, ScorecardRatingConstants.StrongYes]));
        Assert.Equal(2.67m, TicketCompareRules.Average([ScorecardRatingConstants.No, ScorecardRatingConstants.No, ScorecardRatingConstants.StrongYes]));
    }

    [Fact]
    public void AverageText_SaysTheScaleAndTheCount()
    {
        Assert.Equal("No ratings", TicketCompareRules.AverageText(null, 0));
        Assert.Equal("3.5 of 4 (2 ratings)", TicketCompareRules.AverageText(3.5m, 2));
        Assert.Equal("3 of 4 (1 rating)", TicketCompareRules.AverageText(3m, 1));
    }

    [Fact]
    public void YesAndNo_GroupTheFourRatingsInPairs()
    {
        Assert.True(TicketCompareRules.IsYes(ScorecardRatingConstants.StrongYes));
        Assert.True(TicketCompareRules.IsNo(ScorecardRatingConstants.StrongNo));
        Assert.False(TicketCompareRules.IsYes(null));
        Assert.False(TicketCompareRules.IsNo(null));
    }

    private static TicketCompareQueryModel Query(params Guid[] ids) => new() { TicketIds = ids.ToList() };

    [Fact]
    public void TheQuery_AcceptsTwoToFourDifferentTickets()
    {
        Query(Guid.NewGuid(), Guid.NewGuid()).Validate();
        Query(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()).Validate();
        Query(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()).Validate();
    }

    [Fact]
    public void TheLimits_AreTwoAndFour()
    {
        Assert.Equal(2, TicketCompareRules.MinTickets);
        Assert.Equal(4, TicketCompareRules.MaxTickets);
    }

    [Fact]
    public void TheQuery_RefusesFiveTickets()
    {
        var query = Query(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        Assert.Throws<RequestValidationException>(() => query.Validate());
    }

    [Fact]
    public void TheQuery_RefusesNoneOneDuplicatedOrEmptyIds()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        foreach (var query in new[] { Query(), Query(a), Query(a, a), Query(a, Guid.Empty) })
            Assert.Throws<RequestValidationException>(() => query.Validate());
    }
}
