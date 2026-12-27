namespace Nullref.HireHub.Services.Core.Tests;

/// <summary>Renamed/moved from InterviewSlotOfferTokenGeneratorTests (TIER0-CHUNK13-SPEC.md §0
/// Decision 3) — a pure rename/move, no prior test file existed to move from (no dedicated test
/// coverage existed for InterviewSlotOfferTokenGenerator before this chunk), so this is new
/// coverage for the (behaviourally unchanged) generator under its new name/namespace.</summary>
public class OpaqueTokenGeneratorTests
{
    [Fact]
    public void Generate_ReturnsAUrlSafeStringOfTheExpectedLength()
    {
        var token = OpaqueTokenGenerator.Generate();

        // 32 bytes (256 bits) base64-encoded is 44 characters before padding is stripped; the
        // trailing "=" padding is always removed by TrimEnd('='), so this length is fixed.
        Assert.Equal(43, token.Length);
        Assert.DoesNotContain('+', token);
        Assert.DoesNotContain('/', token);
        Assert.DoesNotContain('=', token);
    }

    [Fact]
    public void Generate_ProducesDistinctValuesAcrossCalls()
    {
        var tokens = Enumerable.Range(0, 100).Select(_ => OpaqueTokenGenerator.Generate()).ToList();

        Assert.Equal(tokens.Count, tokens.Distinct().Count());
    }
}
