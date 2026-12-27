using Xunit;

namespace Nullref.HireHub.Geo.Tests;

public class UsZipTests
{
    [Theory]
    [InlineData("97201", "97201")]
    [InlineData(" 97201 ", "97201")]
    [InlineData("97201-1234", "97201-1234")]
    [InlineData("972011234", "97201-1234")]
    [InlineData(" 97201-1234\t", "97201-1234")]
    [InlineData("00601", "00601")]
    [InlineData("9720", null)]
    [InlineData("972011", null)]
    [InlineData("97201-12", null)]
    [InlineData("97201 1234", null)]
    [InlineData("ABCDE", null)]
    [InlineData("97 201", null)]
    [InlineData("97201-", null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Normalize_Table(string? input, string? expected)
    {
        Assert.Equal(expected, UsZip.Normalize(input));
        Assert.Equal(expected is not null, UsZip.IsWellFormed(input));
    }

    [Theory]
    [InlineData("97201", "97201")]
    [InlineData("97201-1234", "97201")]
    [InlineData(" 972011234 ", "97201")]
    [InlineData("Portland", null)]
    [InlineData(null, null)]
    public void Zip5_IsTheFirstFiveDigits(string? input, string? expected) => Assert.Equal(expected, UsZip.Zip5(input));

    [Fact]
    public void Normalize_RejectsNonAsciiDigits()
    {
        Assert.Null(UsZip.Normalize("٩٧٢٠١")); // Arabic-Indic digits
    }

    [Fact]
    public void Normalize_IsIdempotentAndFitsTheColumn()
    {
        var once = UsZip.Normalize("972011234")!;
        Assert.Equal(once, UsZip.Normalize(once));
        Assert.True(once.Length <= 10);
    }
}
