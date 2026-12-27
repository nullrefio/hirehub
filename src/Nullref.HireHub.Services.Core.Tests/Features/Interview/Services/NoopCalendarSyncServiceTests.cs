using Nullref.HireHub.Services.Core.Features.Interview.Models;
using Nullref.HireHub.Services.Core.Features.Interview.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Interview.Services;

/// <summary>TIER0-CHUNK10-SPEC.md §0 Decision 7 — the placeholder produces no artifact a test can
/// inspect on disk, so this only needs to assert Sync/Unsync don't throw.</summary>
public class NoopCalendarSyncServiceTests
{
    [Fact]
    public async Task Sync_DoesNotThrow()
    {
        var service = new NoopCalendarSyncService(NullLogger<NoopCalendarSyncService>.Instance);

        await service.Sync(new InterviewPanelModel
        {
            Id = Guid.NewGuid(),
            TicketId = Guid.NewGuid(),
            ScheduledStart = DateTime.UtcNow,
            ScheduledEnd = DateTime.UtcNow.AddHours(1),
            ParticipantUserIds = [Guid.NewGuid()],
        });
    }

    [Fact]
    public async Task Unsync_DoesNotThrow()
    {
        var service = new NoopCalendarSyncService(NullLogger<NoopCalendarSyncService>.Instance);

        await service.Unsync(Guid.NewGuid());
    }
}
