using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.ApplicationIntegrity.Services;

/// <summary>TIER0-CHUNK22-SPEC.md §0 Decision 16 — the placeholder produces no artifact a test
/// can inspect on disk, so this only needs to assert RequestVerification returns NotSupported and
/// doesn't throw (mirrors NoopCalendarSyncServiceTests' own minimal shape).</summary>
public class NoopIdentityVerificationServiceTests
{
    [Fact]
    public async Task RequestVerification_ReturnsNotSupported_AndDoesNotThrow()
    {
        var service = new NoopIdentityVerificationService(NullLogger<NoopIdentityVerificationService>.Instance);

        var result = await service.RequestVerification(Guid.NewGuid());

        Assert.Equal(IdentityVerificationStatusConstants.NotSupported, result);
    }
}
