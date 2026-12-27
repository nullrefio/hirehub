using Nullref.HireHub.Services.Core.Features.Tenant.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Tenant.Utilities;

public class SlugGeneratorTests
{
    [Theory]
    [InlineData("Acme Corp", "acme-corp")]
    [InlineData("  Acme Corp  ", "acme-corp")]
    [InlineData("Acme, Inc.", "acme-inc")]
    [InlineData("ACME", "acme")]
    [InlineData("Bob's Widgets & Co.", "bob-s-widgets-co")]
    public void Base_SlugifiesTheName(string input, string expected)
    {
        Assert.Equal(expected, SlugGenerator.Base(input, 80));
    }

    [Fact]
    public void Base_FallsBackToTenant_WhenNothingAlphanumericSurvives()
    {
        Assert.Equal("tenant", SlugGenerator.Base("!!! ??? ---", 80));
    }

    [Fact]
    public void Base_FallsBackToTenant_ForEmptyInput()
    {
        Assert.Equal("tenant", SlugGenerator.Base("", 80));
    }

    [Fact]
    public void Base_TruncatesToMaxLength_WithoutATrailingHyphen()
    {
        var slug = SlugGenerator.Base(new string('a', 100), 10);
        Assert.Equal(10, slug.Length);
        Assert.DoesNotContain("-", slug);
    }

    [Fact]
    public void WithSuffix_AppendsTheSuffix()
    {
        Assert.Equal("acme-corp-2", SlugGenerator.WithSuffix("acme-corp", 2, 80));
    }

    [Fact]
    public void WithSuffix_TruncatesTheBase_NotTheSuffix_ToFitMaxLength()
    {
        var slug = SlugGenerator.WithSuffix(new string('a', 20), 2, 10);
        Assert.Equal(10, slug.Length);
        Assert.EndsWith("-2", slug);
    }
}
