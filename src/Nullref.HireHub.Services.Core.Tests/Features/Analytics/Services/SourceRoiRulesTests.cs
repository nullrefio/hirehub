using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 69: the pure rules of the cost-per-source report (months, cost-per figures, small-N, order, mixed currencies, the money gate), without a database.</summary>
public class SourceRoiRulesTests
{
    private static readonly DateOnly Today = new(2026, 10, 29);
    private static readonly Guid ClientA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ClientB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly string KeyA = "client:" + ClientA.ToString("N");
    private static readonly string KeyB = "client:" + ClientB.ToString("N");

    private static RoiTicket T(string key, string name, SourceYieldStageConstants stage = SourceYieldStageConstants.Screened, bool started = false, decimal? gp = null, Guid? client = null)
        => new(key, name, client, stage, started, gp);

    private static RoiSpend S(string key, string name, int month, decimal amount, string currency = "USD", Guid? client = null)
        => new(key, name, client, new DateOnly(2026, month, 1), amount, currency);

    private static IEnumerable<RoiTicket> Many(int count, Func<int, RoiTicket> make) => Enumerable.Range(0, count).Select(make);

    // ------------------------------------------------------------------------------------ months

    [Fact]
    public void SnapToMonths_WidensToWholeMonths()
    {
        var (from, to) = SourceRoiRules.SnapToMonths(new DateOnly(2026, 3, 17), new DateOnly(2026, 8, 2), Today);

        Assert.Equal(new DateOnly(2026, 3, 1), from);
        Assert.Equal(new DateOnly(2026, 8, 31), to);
    }

    [Fact]
    public void SnapToMonths_DefaultsToTheSixMonthsEndingWithTheCurrentMonth()
    {
        var (from, to) = SourceRoiRules.SnapToMonths(null, null, Today);

        Assert.Equal(new DateOnly(2026, 5, 1), from);
        Assert.Equal(new DateOnly(2026, 10, 31), to);
    }

    [Fact]
    public void SnapToMonths_AMissingStartIsSixMonthsBeforeTheEnd_AMissingEndIsToday()
    {
        Assert.Equal((new DateOnly(2025, 10, 1), new DateOnly(2026, 3, 31)), SourceRoiRules.SnapToMonths(null, new DateOnly(2026, 3, 10), Today));
        Assert.Equal((new DateOnly(2026, 8, 1), new DateOnly(2026, 10, 31)), SourceRoiRules.SnapToMonths(new DateOnly(2026, 8, 20), null, Today));
    }

    [Fact]
    public void SnapToMonths_TwelveMonthsPass_ThirteenAreRefused()
    {
        var (from, to) = SourceRoiRules.SnapToMonths(new DateOnly(2025, 11, 20), new DateOnly(2026, 10, 1), Today);
        Assert.Equal(12, SourceRoiRules.MonthsBetween(from, to));

        var ex = Assert.Throws<RequestValidationException>(() => SourceRoiRules.SnapToMonths(new DateOnly(2025, 10, 31), new DateOnly(2026, 10, 1), Today));
        Assert.Contains("12 months", ex.Errors.SelectMany(x => x.Value).Select(x => x.Message).Single());
    }

    [Fact]
    public void SnapToMonths_FromAfterTo_IsRefused_EvenWithinOneMonth()
    {
        Assert.Throws<RequestValidationException>(() => SourceRoiRules.SnapToMonths(new DateOnly(2026, 9, 20), new DateOnly(2026, 9, 10), Today));
        Assert.Throws<RequestValidationException>(() => SourceRoiRules.SnapToMonths(new DateOnly(2026, 11, 20), null, Today));
    }

    // ------------------------------------------------------------------------------------ cost per

    [Fact]
    public void Per_IsNullWithoutSpend_AndWithoutACount_NeverZero()
    {
        Assert.Null(SourceRoiRules.Per(null, 4));
        Assert.Null(SourceRoiRules.Per(1000m, 0));
        Assert.Null(SourceRoiRules.Per(1000m, null));
        Assert.Equal(0m, SourceRoiRules.Per(0m, 4));
    }

    [Fact]
    public void Per_RoundsToTheCent_AwayFromZero()
    {
        Assert.Equal(333.33m, SourceRoiRules.Per(1000m, 3));
        Assert.Equal(0.01m, SourceRoiRules.Per(0.05m, 10));
        Assert.Equal(423.53m, SourceRoiRules.Per(7200m, 17));
    }

    [Fact]
    public void Build_WorksOutEachCostPer_AndGpPerDollar_WithTheirParts()
    {
        var tickets = Many(10, i => T(KeyA, "Northwind Therapy", i switch
        {
            < 2 => SourceYieldStageConstants.Placed,
            < 4 => SourceYieldStageConstants.Offered,
            < 6 => SourceYieldStageConstants.Interviewed,
            < 7 => SourceYieldStageConstants.Submitted,
            _ => SourceYieldStageConstants.Screened,
        }, started: i < 2, gp: i < 2 ? 1500m : null, client: ClientA)).ToList();
        var spend = new[] { S(KeyA, "Northwind Therapy", 9, 1200m, client: ClientA), S(KeyA, "Northwind Therapy", 10, 1200m, client: ClientA) };

        var row = Assert.Single(SourceRoiRules.Build(tickets, spend, true));

        Assert.Equal((10, 7, 2), (row.ApplicationCount, row.SubmittalCount, row.StartCount));
        Assert.Equal(2400m, row.Spend);
        Assert.Equal(2, row.MonthsWithSpend);
        Assert.Equal(240m, row.CostPerApplication);
        Assert.Equal(342.86m, row.CostPerSubmittal);
        Assert.Equal(1200m, row.CostPerStart);
        Assert.Equal(3000m, row.GrossProfit);
        Assert.Equal(1.25m, row.GpPerDollar);
        Assert.True(row.IsIntegrationClient);
        Assert.Equal(ClientA, row.IntegrationClientId);
    }

    [Fact]
    public void ASourceWithNoSpendRow_HasNoSpend_AndNoCostPer_NotZero()
    {
        var row = Assert.Single(SourceRoiRules.Build(Many(6, _ => T("source:referral", "Referral", started: true, gp: 100m)), [], true));

        Assert.Null(row.Spend);
        Assert.Equal(0, row.MonthsWithSpend);
        Assert.Null(row.CostPerApplication);
        Assert.Null(row.CostPerSubmittal);
        Assert.Null(row.CostPerStart);
        Assert.Null(row.GpPerDollar);
        Assert.Equal(600m, row.GrossProfit);
    }

    [Fact]
    public void ASourceWithSpendAndNoStarts_HasNoCostPerStart_AndAZeroGpPerDollar()
    {
        var row = Assert.Single(SourceRoiRules.Build(Many(5, _ => T(KeyB, "Harborside Nursing", client: ClientB)), [S(KeyB, "Harborside Nursing", 10, 3200m, client: ClientB)], true));

        Assert.Equal(0, row.StartCount);
        Assert.Equal(640m, row.CostPerApplication);
        Assert.Null(row.CostPerStart);
        Assert.Equal(0m, row.GrossProfit);
        Assert.Equal(0m, row.GpPerDollar);
    }

    [Fact]
    public void StartsWithNoRates_GiveNoGrossProfit_ButAreCountedAsStarts()
    {
        var tickets = Many(5, i => T(KeyA, "A", started: i < 2, gp: null, client: ClientA)).ToList();

        var rows = SourceRoiRules.Build(tickets, [S(KeyA, "A", 10, 500m, client: ClientA)], true);

        var row = Assert.Single(rows);
        Assert.Equal(2, row.StartCount);
        Assert.Equal(250m, row.CostPerStart);
        Assert.Null(row.GrossProfit);
        Assert.Null(row.GpPerDollar);
        Assert.Equal(2, SourceRoiRules.StartsWithoutRates(tickets, rows));
    }

    // ------------------------------------------------------------------------------------ small-N

    [Theory]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void ASourceUnderFiveApplications_IsReducedToItsN_ButItsSpendIsKept(int applications, bool suppressed)
    {
        var tickets = Many(applications, _ => T(KeyA, "A", SourceYieldStageConstants.Placed, started: true, gp: 100m, client: ClientA));

        var row = Assert.Single(SourceRoiRules.Build(tickets, [S(KeyA, "A", 10, 900m, client: ClientA)], true));

        Assert.Equal(applications, row.ApplicationCount);
        Assert.Equal(suppressed, row.IsSuppressed);
        Assert.Equal(900m, row.Spend);
        Assert.Equal(1, row.MonthsWithSpend);
        Assert.Equal(!suppressed, row.SubmittalCount != null);
        Assert.Equal(!suppressed, row.StartCount != null);
        Assert.Equal(!suppressed, row.CostPerStart != null);
        Assert.Equal(!suppressed, row.CostPerApplication != null);
        Assert.Equal(!suppressed, row.GrossProfit != null);
        Assert.Equal(!suppressed, row.GpPerDollar != null);
    }

    [Fact]
    public void ASourceWithSpendAndNoApplications_IsNotSuppressed_AndIsListedFirst()
    {
        var tickets = Many(8, _ => T(KeyA, "Northwind Therapy", SourceYieldStageConstants.Placed, started: true, gp: 100m, client: ClientA));
        var spend = new[] { S(KeyA, "Northwind Therapy", 10, 5000m, client: ClientA), S("source:indeed sponsored", "Indeed Sponsored", 9, 900m), S("source:indeed sponsored", "Indeed Sponsored", 10, 900m) };

        var rows = SourceRoiRules.Build(tickets, spend, true);

        Assert.Equal(["Indeed Sponsored", "Northwind Therapy"], rows.Select(x => x.Name));
        var sponsored = rows[0];
        Assert.False(sponsored.IsSuppressed);
        Assert.Equal((0, 0, 0), (sponsored.ApplicationCount, sponsored.SubmittalCount, sponsored.StartCount));
        Assert.Equal(1800m, sponsored.Spend);
        Assert.Null(sponsored.CostPerStart);
        Assert.Null(sponsored.CostPerApplication);
    }

    // ------------------------------------------------------------------------------------ order

    [Fact]
    public void Order_SpendWithNoStartsFirst_ThenSpendDescending_ThenApplications_ThenName()
    {
        var tickets = new List<RoiTicket>();
        tickets.AddRange(Many(6, _ => T("source:a", "Alpha", started: true, gp: 1m)));      // spend 100, has starts
        tickets.AddRange(Many(7, _ => T("source:b", "Bravo", started: true, gp: 1m)));      // spend 900, has starts
        tickets.AddRange(Many(5, _ => T("source:c", "Charlie")));                            // spend 300, no starts -> first group
        tickets.AddRange(Many(9, _ => T("source:d", "Delta")));                              // no spend
        tickets.AddRange(Many(5, _ => T("source:e", "Echo")));                               // no spend, fewer applications
        tickets.AddRange(Many(5, _ => T("source:f", "Foxtrot")));                            // no spend, same applications as Echo: by name
        var spend = new[] { S("source:a", "Alpha", 10, 100m), S("source:b", "Bravo", 10, 900m), S("source:c", "Charlie", 10, 300m) };

        var rows = SourceRoiRules.Build(tickets, spend, true);

        Assert.Equal(["Charlie", "Bravo", "Alpha", "Delta", "Echo", "Foxtrot"], rows.Select(x => x.Name));
    }

    [Fact]
    public void Names_AreThoseOfTheTickets_AndTheSameSpellingIsPickedEveryRun()
    {
        var tickets = new[] { T("source:referral", "referral"), T("source:referral", "Referral"), T("source:referral", "Referral"), T("source:referral", "referral"), T("source:referral", "REFERRAL") };

        var row = Assert.Single(SourceRoiRules.Build(tickets, [S("source:referral", "Other spelling", 10, 50m)], true));

        Assert.Equal("REFERRAL", row.Name);
        Assert.Equal(5, row.ApplicationCount);
    }

    // ------------------------------------------------------------------------------------ currencies

    [Fact]
    public void SpendInTwoCurrencies_IsNeverSummed_ItIsNullAndFlagged()
    {
        var tickets = Many(6, _ => T(KeyA, "A", started: true, gp: 10m, client: ClientA));
        var spend = new[] { S(KeyA, "A", 9, 1000m, "USD", ClientA), S(KeyA, "A", 10, 800m, "CAD", ClientA) };

        var row = Assert.Single(SourceRoiRules.Build(tickets, spend, true));

        Assert.Null(row.Spend);
        Assert.True(row.HasMixedCurrency);
        Assert.Equal(2, row.MonthsWithSpend);
        Assert.Null(row.CostPerStart);
        Assert.Null(row.GpPerDollar);
        Assert.Null(SourceRoiRules.CurrencyOf(spend));
        Assert.Null(SourceRoiRules.TotalSpend(spend));
        Assert.Equal("USD", SourceRoiRules.CurrencyOf([S(KeyA, "A", 9, 1m), S(KeyB, "B", 9, 2m)]));
        Assert.Equal(3m, SourceRoiRules.TotalSpend([S(KeyA, "A", 9, 1m), S(KeyB, "B", 9, 2m)]));
    }

    // ------------------------------------------------------------------------------------ money gate

    [Fact]
    public void WithoutMoney_EveryMoneyFieldIsNull_TheSpendIsNotUsed_AndASpendOnlySourceIsNotListed()
    {
        var tickets = Many(6, _ => T(KeyA, "A", SourceYieldStageConstants.Placed, started: true, gp: 500m, client: ClientA)).ToList();
        var spend = new[] { S(KeyA, "A", 10, 1200m, client: ClientA), S("source:indeed sponsored", "Indeed Sponsored", 10, 900m) };

        var rows = SourceRoiRules.Build(tickets, spend, false);

        var row = Assert.Single(rows);
        Assert.Equal((6, 6, 6), (row.ApplicationCount, row.SubmittalCount, row.StartCount));
        Assert.Null(row.Spend);
        Assert.Equal(0, row.MonthsWithSpend);
        Assert.False(row.HasMixedCurrency);
        Assert.Null(row.CostPerApplication);
        Assert.Null(row.CostPerSubmittal);
        Assert.Null(row.CostPerStart);
        Assert.Null(row.GrossProfit);
        Assert.Null(row.GpPerDollar);
    }

    [Theory]
    [InlineData(SourceYieldStageConstants.RejectedEarly, false)]
    [InlineData(SourceYieldStageConstants.AwaitingScreen, false)]
    [InlineData(SourceYieldStageConstants.Screened, false)]
    [InlineData(SourceYieldStageConstants.Submitted, true)]
    [InlineData(SourceYieldStageConstants.Interviewed, true)]
    [InlineData(SourceYieldStageConstants.Offered, true)]
    [InlineData(SourceYieldStageConstants.Placed, true)]
    public void ASubmittal_IsSubmittedOrFurther(SourceYieldStageConstants stage, bool expected)
        => Assert.Equal(expected, SourceRoiRules.CountsAsSubmittal(stage));
}
