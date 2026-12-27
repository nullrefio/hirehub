using Nullref.HireHub.Services.Core.Features.Job.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Job.Utilities;

/// <summary>Chunk 55d: the state parsed from the end of a free-text job location. A state is only returned when it is certain; everything else is null ("Unknown state").</summary>
public class JobLocationStateTests
{
    [Theory]
    [InlineData("Portland, OR", "OR")]
    [InlineData("Austin, TX", "TX")]
    [InlineData("Portland,OR", "OR")]
    [InlineData("  Portland, OR  ", "OR")]
    [InlineData("Portland, OR 97201", "OR")]
    [InlineData("Portland, OR 97201-1234", "OR")]
    [InlineData("Portland, or", "OR")]
    [InlineData("Portland, Or 97201", "OR")]
    [InlineData("Portland OR", "OR")]
    [InlineData("Portland OR 97201", "OR")]
    [InlineData("Washington, DC", "DC")]
    [InlineData("Washington DC", "DC")]
    [InlineData("Washington, DC 20001", "DC")]
    [InlineData("St. Louis, MO", "MO")]
    [InlineData("Austin, TX.", "TX")]
    [InlineData("OR", "OR")]
    [InlineData("Remote, OR", "OR")]
    public void Parse_ReadsATrailingStateCode(string location, string expected)
        => Assert.Equal(expected, JobLocationState.Parse(location));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Remote")]
    [InlineData("Remote - US")]
    [InlineData("Remote — US")]
    [InlineData("Portland, Oregon")]
    [InlineData("Portland")]
    [InlineData("Portland, ZZ")]
    [InlineData("San Juan, PR")]
    [InlineData("Washington, D.C.")]
    [InlineData("Austin, TX (hybrid)")]
    [InlineData("Texas or Oklahoma")]
    [InlineData("work from home or")]
    [InlineData("Portland, OR 9720")]
    [InlineData("Hood River, OR and Portland")]
    [InlineData("97201")]
    public void Parse_ReturnsNull_WhenThereIsNoCertainState(string? location)
        => Assert.Null(JobLocationState.Parse(location));

    [Fact]
    public void Codes_AreTheFiftyStatesAndDc()
    {
        Assert.Equal(51, JobLocationState.Codes.Count);
        Assert.Contains("DC", JobLocationState.Codes);
        Assert.DoesNotContain("PR", JobLocationState.Codes);
        Assert.All(JobLocationState.Codes, c => Assert.Equal(2, c.Length));
    }
}
