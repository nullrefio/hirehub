using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Models;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.SourceSpend;

/// <summary>Chunk 69: the pure rules of source spend: the one matching key, months, sums per currency, and the checks on a saved cell. No database.</summary>
public class SourceSpendRulesTests
{
    private static SaveSourceSpendModel Valid() => new() { Source = "Indeed", Month = new DateOnly(2026, 10, 1), Amount = 1200m, Currency = "USD" };

    private static void Refuses(SaveSourceSpendModel model, string member)
    {
        var ex = Assert.Throws<RequestValidationException>(model.Validate);
        Assert.True(ex.Errors.ContainsKey(member), string.Join(',', ex.Errors.Keys));
    }

    [Fact]
    public void KeyFor_IgnoresCaseAndSurroundingSpaces_ForTextSources()
    {
        Assert.Equal("source:indeed", SourceSpendRules.KeyFor(null, "Indeed"));
        Assert.Equal(SourceSpendRules.KeyFor(null, "Indeed"), SourceSpendRules.KeyFor(null, " indeed "));
        Assert.Equal(SourceSpendRules.KeyFor(null, "Indeed"), SourceSpendRules.KeyFor(null, "INDEED"));
        Assert.NotEqual(SourceSpendRules.KeyFor(null, "Indeed"), SourceSpendRules.KeyFor(null, "Indeed.com"));
    }

    [Fact]
    public void KeyFor_AClientIsMatchedById_WhateverItsLabel()
    {
        var id = Guid.NewGuid();

        Assert.Equal("client:" + id.ToString("N"), SourceSpendRules.KeyFor(id, "Northwind Therapy"));
        Assert.Equal(SourceSpendRules.KeyFor(id, "Northwind Therapy"), SourceSpendRules.KeyFor(id, "A new label"));
        Assert.Equal(SourceSpendRules.KeyFor(id, "x"), SourceSpendRules.KeyFor(id, string.Empty));
        Assert.NotEqual(SourceSpendRules.KeyFor(id, "x"), SourceSpendRules.KeyFor(Guid.NewGuid(), "x"));
    }

    [Fact]
    public void TheKeyIsTheOneTheYieldReportGroupsOn()
    {
        var id = Guid.NewGuid();
        Assert.Equal(SourceYieldRules.SourceKey(null, SourceYieldRules.SourceName(null, "  Referral ")), SourceSpendRules.KeyFor(null, "Referral"));
        Assert.Equal(SourceYieldRules.SourceKey(id, SourceYieldRules.SourceName("Northwind", "Label / sub")), SourceSpendRules.KeyFor(id, "anything"));
    }

    [Theory]
    [InlineData("Manual (recruiter-added)")]
    [InlineData("  manual (RECRUITER-added) ")]
    public void TheManualLabel_IsRefused(string source)
    {
        Assert.True(SourceSpendRules.IsManual(source));
        var model = Valid();
        model.Source = source;
        Refuses(model, nameof(model.Source));
    }

    [Fact]
    public void Months_ListsEveryMonthFirstDay_AndNothingWhenBackwards()
    {
        Assert.Equal([new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 1)], SourceSpendRules.Months(new DateOnly(2026, 11, 20), new DateOnly(2027, 1, 5)));
        Assert.Empty(SourceSpendRules.Months(new DateOnly(2026, 12, 1), new DateOnly(2026, 11, 1)));
        Assert.Equal(new DateOnly(2026, 2, 28), SourceSpendRules.LastOfMonth(new DateOnly(2026, 2, 3)));
    }

    [Fact]
    public void Sum_OneCurrencyAdds_TwoCurrenciesAreFlagged_NoneIsNull()
    {
        Assert.Equal((null, null, false), SourceSpendRules.Sum([]));
        Assert.Equal((300m, "USD", false), SourceSpendRules.Sum([(100m, "USD"), (200m, "usd")]));
        Assert.Equal((null, null, true), SourceSpendRules.Sum([(100m, "USD"), (200m, "CAD")]));
    }

    [Fact]
    public void ASavedCell_MustBeAValidMonthAmountAndCurrency()
    {
        Valid().Validate();

        var notFirst = Valid();
        notFirst.Month = new DateOnly(2026, 10, 2);
        Refuses(notFirst, nameof(notFirst.Month));

        var negative = Valid();
        negative.Amount = -1m;
        Refuses(negative, nameof(negative.Amount));

        var tooMuch = Valid();
        tooMuch.Amount = 10_000_000.01m;
        Refuses(tooMuch, nameof(tooMuch.Amount));

        var fractions = Valid();
        fractions.Amount = 10.005m;
        Refuses(fractions, nameof(fractions.Amount));

        var currency = Valid();
        currency.Currency = "US";
        Refuses(currency, nameof(currency.Currency));

        var digits = Valid();
        digits.Currency = "U5D";
        Refuses(digits, nameof(digits.Currency));

        var cleared = Valid();
        cleared.Amount = null;
        cleared.Validate();
        var max = Valid();
        max.Amount = 10_000_000m;
        max.Validate();
    }

    [Fact]
    public void ASavedCell_NeedsExactlyOneOfSourceAndClient()
    {
        var both = Valid();
        both.IntegrationClientId = Guid.NewGuid();
        var neither = Valid();
        neither.Source = "  ";
        var client = Valid();
        client.Source = null;
        client.IntegrationClientId = Guid.NewGuid();

        Refuses(both, nameof(both.Source));
        Refuses(neither, nameof(neither.Source));
        client.Validate();

        var long100 = Valid();
        long100.Source = new string('x', 101);
        Refuses(long100, nameof(long100.Source));
        var note = Valid();
        note.Note = new string('n', 501);
        Refuses(note, nameof(note.Note));
    }
}
