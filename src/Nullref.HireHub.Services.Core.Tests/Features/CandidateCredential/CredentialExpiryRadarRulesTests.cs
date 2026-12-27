using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>Chunk 53b: the pure radar rules. Weeks are counted from today (week 0 = today to today + 6), every date is a DateOnly, so no time zone or daylight-saving change can move a bar.</summary>
public class CredentialExpiryRadarRulesTests
{
    private static readonly DateOnly Today = new(2026, 10, 3);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(6, 0)]
    [InlineData(7, 1)]
    [InlineData(13, 1)]
    [InlineData(14, 2)]
    [InlineData(83, 11)]
    [InlineData(84, 12)]
    [InlineData(90, 12)]
    public void WeekIndex_CountsSevenDayWeeksFromToday(int daysAhead, int week)
        => Assert.Equal(week, CredentialExpiryRadar.WeekIndex(Today.AddDays(daysAhead), Today, 13));

    [Theory]
    [InlineData(91)]
    [InlineData(400)]
    [InlineData(-1)]
    [InlineData(-30)]
    public void WeekIndex_IsNull_ForADayBeforeTodayOrAfterTheLastWeek(int daysAhead)
        => Assert.Null(CredentialExpiryRadar.WeekIndex(Today.AddDays(daysAhead), Today, 13));

    [Theory]
    [InlineData(90, 13)]
    [InlineData(91, 13)]
    [InlineData(92, 14)]
    [InlineData(7, 1)]
    [InlineData(8, 2)]
    [InlineData(1, 1)]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(182, 26)]
    [InlineData(5000, 26)]
    public void WeekCount_RoundsUpToWholeWeeks_WithinOneToTwentySix(int days, int weeks)
        => Assert.Equal(weeks, CredentialExpiryRadar.WeekCount(days));

    [Fact]
    public void NinetyDays_AreExactlyThirteenWeeks_EndingOnDayNinety()
        => Assert.Equal(Today.AddDays(90), CredentialExpiryRadar.LastDay(Today, CredentialExpiryRadar.WeekCount(90)));

    [Fact]
    public void TheWeeks_AreSevenDaysEach_AndTouchWithoutAGap_AcrossAYearEnd_ALeapDay_AndDaylightSavingChanges()
    {
        foreach (var start in new[] { new DateOnly(2027, 12, 20), new DateOnly(2028, 2, 20), new DateOnly(2026, 3, 1), new DateOnly(2026, 10, 25) })
        {
            var (weeks, _) = CredentialExpiryRadar.Bucket([], start, 13);

            Assert.Equal(13, weeks.Count);
            Assert.Equal(start, weeks[0].StartsOn);
            Assert.True(weeks[0].IsCurrentWeek);
            Assert.All(weeks.Skip(1), w => Assert.False(w.IsCurrentWeek));
            for (var i = 0; i < weeks.Count; i++)
            {
                Assert.Equal(i, weeks[i].Index);
                Assert.Equal(6, weeks[i].EndsOn.DayNumber - weeks[i].StartsOn.DayNumber);
                if (i > 0)
                    Assert.Equal(1, weeks[i].StartsOn.DayNumber - weeks[i - 1].EndsOn.DayNumber);
            }

            Assert.Equal(start.AddDays(90), weeks[12].EndsOn);
        }
    }

    [Fact]
    public void ALeapDay_IsAnOrdinaryDay()
    {
        var start = new DateOnly(2028, 2, 25);

        Assert.Equal(0, CredentialExpiryRadar.WeekIndex(new DateOnly(2028, 3, 2), start, 13));
        Assert.Equal(1, CredentialExpiryRadar.WeekIndex(new DateOnly(2028, 3, 3), start, 13));
    }

    [Theory]
    [InlineData(CredentialCategoryConstants.License, CredentialRadarGroupConstants.Licence)]
    [InlineData(CredentialCategoryConstants.Certification, CredentialRadarGroupConstants.LifeSupport)]
    [InlineData(CredentialCategoryConstants.Health, CredentialRadarGroupConstants.Health)]
    [InlineData(CredentialCategoryConstants.Identity, CredentialRadarGroupConstants.Other)]
    [InlineData(CredentialCategoryConstants.Other, CredentialRadarGroupConstants.Other)]
    public void EveryCategory_RollsUpToOneOfTheFourBars(CredentialCategoryConstants category, CredentialRadarGroupConstants group)
        => Assert.Equal(group, CredentialExpiryRadar.GroupOf(category));

    [Fact]
    public void Bucket_StacksByGroup_AndTheBarsAddUpToTheTotal()
    {
        var rows = new (DateOnly, CredentialRadarGroupConstants)[]
        {
            (Today.AddDays(2), CredentialRadarGroupConstants.Licence),
            (Today.AddDays(2), CredentialRadarGroupConstants.Licence),
            (Today.AddDays(6), CredentialRadarGroupConstants.LifeSupport),
            (Today.AddDays(7), CredentialRadarGroupConstants.Health),
            (Today.AddDays(8), CredentialRadarGroupConstants.Other),
            (Today.AddDays(8), CredentialRadarGroupConstants.Health),
        };

        var (weeks, expired) = CredentialExpiryRadar.Bucket(rows, Today, 13);

        Assert.Equal((2, 1, 0, 0, 3), Counts(weeks[0].Counts));
        Assert.Equal((0, 0, 2, 1, 3), Counts(weeks[1].Counts));
        Assert.Equal(6, weeks.Sum(w => w.Counts.Total));
        Assert.Equal(0, expired.Total);
        Assert.All(weeks, w => Assert.Equal(w.Counts.Licence + w.Counts.LifeSupport + w.Counts.Health + w.Counts.Other, w.Counts.Total));
    }

    [Fact]
    public void Bucket_PutsYesterdayAndEarlier_InTheAlreadyExpiredBand_UpToTheLookback()
    {
        var rows = new (DateOnly, CredentialRadarGroupConstants)[]
        {
            (Today, CredentialRadarGroupConstants.Licence),
            (Today.AddDays(-1), CredentialRadarGroupConstants.Licence),
            (Today.AddDays(-CredentialExpiryRadar.ExpiredLookbackDays), CredentialRadarGroupConstants.Health),
            (Today.AddDays(-CredentialExpiryRadar.ExpiredLookbackDays - 1), CredentialRadarGroupConstants.Other),
            (Today.AddDays(91), CredentialRadarGroupConstants.Other),
        };

        var (weeks, expired) = CredentialExpiryRadar.Bucket(rows, Today, 13);

        Assert.Equal((1, 0, 1, 0, 2), Counts(expired));
        Assert.Equal(1, weeks[0].Counts.Total);
        Assert.Equal(1, weeks.Sum(w => w.Counts.Total));
    }

    private static (int Licence, int LifeSupport, int Health, int Other, int Total) Counts(CredentialExpiryCountsModel c)
        => (c.Licence, c.LifeSupport, c.Health, c.Other, c.Total);
}
