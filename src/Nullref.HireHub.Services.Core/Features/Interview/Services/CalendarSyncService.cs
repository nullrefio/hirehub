using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Interview.Models;

namespace Nullref.HireHub.Services.Core.Features.Interview.Services;

public interface ICalendarSyncService
{
    Task Sync(InterviewPanelModel panel);
    Task Unsync(Guid interviewPanelId);
}

/// <summary>
/// A STATED PLACEHOLDER (TIER0-CHUNK10-SPEC.md §0 Decision 7) — explicitly not real Google/
/// Outlook two-way calendar sync. That needs an OAuth app registration with Google and Microsoft,
/// per-user consent, and a token-refresh/webhook infrastructure this repo has never had any piece
/// of — the same category of infrastructure/vendor decision TIER0-CHUNK7-SPEC.md applied to
/// resume storage (LocalDiskResumeStorageService) and TIER0-CHUNK9-SPEC.md applied to email
/// delivery (LoggingEmailSender). Unlike those two, this one needs no configuration at all: it
/// has nothing to persist, only to log. Swapping in a real Google/Outlook sync later only touches
/// this one implementation, never ICalendarSyncService's shape or any caller.
///
/// Notably the simplest of the three placeholders so far — it makes no network call and produces
/// no artifact a test can inspect on disk, so its own unit test only needs to assert it doesn't
/// throw and calls the logger (a real implementation's own failures would surface normally; this
/// one simply cannot fail in a way worth modelling).
/// </summary>
[ScopedLifetime]
public class NoopCalendarSyncService(ILogger<NoopCalendarSyncService> logger) : ICalendarSyncService
{
    public Task Sync(InterviewPanelModel panel)
    {
        logger.LogInformation(
            "Calendar sync placeholder: would sync InterviewPanel {InterviewPanelId} for Ticket {TicketId} ({ScheduledStart:O}-{ScheduledEnd:O}), {ParticipantCount} participant(s). No real calendar integration exists (TIER0-CHUNK10-SPEC.md §0 Decision 7).",
            panel.Id, panel.TicketId, panel.ScheduledStart, panel.ScheduledEnd, panel.ParticipantUserIds.Count);

        return Task.CompletedTask;
    }

    public Task Unsync(Guid interviewPanelId)
    {
        logger.LogInformation(
            "Calendar sync placeholder: would unsync InterviewPanel {InterviewPanelId}. No real calendar integration exists (TIER0-CHUNK10-SPEC.md §0 Decision 7).",
            interviewPanelId);

        return Task.CompletedTask;
    }
}
