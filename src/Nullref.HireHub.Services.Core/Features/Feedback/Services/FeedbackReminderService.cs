using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Chat.Services;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Feedback.Utilities;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Feedback.Services;

public interface IFeedbackReminderService
{
    /// <summary>One tenant's whole reminder step, at the current time. Background-only: called from
    /// AutomationPollingBackgroundService's feedback loop, never from a controller, so no [QueryMethod]/[CommandMethod]. Returns the
    /// number of reminders sent to interviewers (copies to recruiters are not counted).</summary>
    Task<int> SendReminders();

    /// <summary>The same step with the clock passed in, so the timing rules are testable.</summary>
    Task<int> SendReminders(DateTime nowUtc);
}

/// <summary>
/// Reminders for overdue interview feedback (Chunk 50a). A panel is finished when it is Scheduled and its ScheduledEnd has passed;
/// an interviewer's feedback is overdue when the panel's kit has no Submitted scorecard from them. Reminder 1 goes to the
/// interviewer N hours after ScheduledEnd, reminder 2 at 3N hours (with a copy to the job's Recruiters); never more than two per
/// interviewer per panel. N is Company.FeedbackReminderAfterHours, and Company.FeedbackRemindersEnabled is the only gate, checked
/// here and nowhere else (the same "the flag lives in the service" shape as SendDigests).
///
/// Skipped: cancelled panels, panels without a kit (there is nothing to submit yet), deleted tickets, tickets that are Hired,
/// Rejected or Withdrawn, participants who are inactive or have no email, and panels that ended more than
/// <see cref="FeedbackReminderRules.CatchUpWindow"/> after reminder 2 was due.
///
/// Idempotency: the FeedbackReminder row (unique on panel, user, number) is saved BEFORE the email is sent, so a second run, or a
/// second process, that races this one loses on the unique index and sends nothing. If the send then fails the row is removed
/// again so the next tick retries; that means a crash between the save and the send loses that one reminder (at most once, never
/// twice). Staff emails, not candidate emails, so the body is code and not a tenant email template.
///
/// Chunk 50b: once a panel's interviewer reminders for a number have been recorded and sent, ONE FeedbackOverdue chat event is
/// published for that panel and number (with how many interviewers were reminded), not one per interviewer. Publishing never
/// throws and never waits for the network (IChatNotifier only queues).
/// </summary>
[ScopedLifetime]
public class FeedbackReminderService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    IEmailSender emailSender,
    IConfiguration configuration,
    IChatNotifier? chatNotifier,
    INotificationEvents? notificationEvents)
    : ServiceBase(serviceConfiguration), IFeedbackReminderService
{
    /// <summary>Chat notifier but no mobile notifications (tests): nothing is written to the notification inbox.</summary>
    public FeedbackReminderService(
        IServiceConfiguration serviceConfiguration,
        IJobAuthorizationService jobAuthorizationService,
        IEmailSender emailSender,
        IConfiguration configuration,
        IChatNotifier? chatNotifier)
        : this(serviceConfiguration, jobAuthorizationService, emailSender, configuration, chatNotifier, null)
    {
    }

    /// <summary>Without chat notifications (tests that do not care): no FeedbackOverdue event is published. DI uses the constructor
    /// with the notifier.</summary>
    public FeedbackReminderService(
        IServiceConfiguration serviceConfiguration,
        IJobAuthorizationService jobAuthorizationService,
        IEmailSender emailSender,
        IConfiguration configuration)
        : this(serviceConfiguration, jobAuthorizationService, emailSender, configuration, null, null)
    {
    }

    public Task<int> SendReminders() => SendReminders(DateTime.UtcNow);

    public async Task<int> SendReminders(DateTime nowUtc)
    {
        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
        if (company is not { FeedbackRemindersEnabled: true })
            return 0;

        var afterHours = Math.Clamp(company.FeedbackReminderAfterHours, 1, 168);

        var firstDueBefore = nowUtc.AddHours(-afterHours);
        var oldest = FeedbackReminderRules.OldestScheduledEnd(nowUtc, afterHours);
        var panels = await TenantContext.InterviewPanel.AsNoTracking()
            .Where(x => x.Status == InterviewPanelStatusConstants.Scheduled && x.ScheduledEnd <= firstDueBefore && x.ScheduledEnd >= oldest)
            .ToListAsync();
        if (panels.Count == 0)
            return 0;

        var panelIds = panels.Select(x => x.Id).ToList();
        var kits = await TenantContext.InterviewKit.AsNoTracking()
            .Where(x => panelIds.Contains(x.InterviewPanelId))
            .ToListAsync();
        if (kits.Count == 0)
            return 0;

        var kitIds = kits.Select(x => x.Id).ToList();
        var participants = await TenantContext.InterviewPanelParticipant.AsNoTracking()
            .Where(x => panelIds.Contains(x.InterviewPanelId))
            .ToListAsync();
        var submitted = (await TenantContext.ScorecardSubmission.AsNoTracking()
                .Where(x => kitIds.Contains(x.InterviewKitId) && x.Status == ScorecardSubmissionStatusConstants.Submitted)
                .Select(x => new { x.InterviewKitId, x.InterviewerUserId })
                .ToListAsync())
            .Select(x => (x.InterviewKitId, x.InterviewerUserId))
            .ToHashSet();
        var alreadySent = (await TenantContext.FeedbackReminder.AsNoTracking()
                .Where(x => panelIds.Contains(x.InterviewPanelId))
                .Select(x => new { x.InterviewPanelId, x.UserId, x.ReminderNumber })
                .ToListAsync())
            .Select(x => (x.InterviewPanelId, x.UserId, x.ReminderNumber))
            .ToHashSet();

        var ticketIds = panels.Select(x => x.TicketId).Distinct().ToList();
        var tickets = await TenantContext.Ticket.AsNoTracking().Where(x => ticketIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        var stageIds = tickets.Values.Select(x => x.CurrentStageId).Distinct().ToList();
        var stages = await TenantContext.PipelineStage.AsNoTracking().Where(x => stageIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        var jobIds = tickets.Values.Select(x => x.JobId).Distinct().ToList();
        var jobs = await TenantContext.Job.AsNoTracking().Where(x => jobIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        var candidateIds = tickets.Values.Select(x => x.CandidateId).Distinct().ToList();
        var candidates = await TenantContext.Candidate.AsNoTracking().Where(x => candidateIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        var users = await TenantContext.UserAccount.AsNoTracking()
            .Where(x => x.IsActive && x.Email != string.Empty)
            .ToDictionaryAsync(x => x.UserId);
        var recruitersByJob = (await TenantContext.JobRoleActor.AsNoTracking()
                .Where(x => x.JobRole == JobRoleConstants.Recruiter && jobIds.Contains(x.JobId))
                .Select(x => new { x.JobId, x.UserId })
                .ToListAsync())
            .ToLookup(x => x.JobId, x => x.UserId);

        var baseUrl = (configuration["AppBaseUrl"] is { Length: > 0 } app ? app : configuration["PublicSiteBaseUrl"])?.Trim().TrimEnd('/');
        var kitByPanel = kits.ToDictionary(x => x.InterviewPanelId);

        var sent = 0;
        foreach (var panel in panels.OrderBy(x => x.ScheduledEnd))
        {
            if (!kitByPanel.TryGetValue(panel.Id, out var kit)) continue;
            if (!tickets.TryGetValue(panel.TicketId, out var ticket) || ticket.IsDeleted) continue;
            if (!stages.TryGetValue(ticket.CurrentStageId, out var stage) || IsClosed(stage.Kind)) continue;
            if (!jobs.TryGetValue(ticket.JobId, out var job) || !candidates.TryGetValue(ticket.CandidateId, out var candidate)) continue;

            var number = FeedbackReminderRules.DueNumber(panel.ScheduledEnd, afterHours, nowUtc);
            if (number == null) continue;

            var candidateName = $"{candidate.FirstName} {candidate.LastName}".Trim();
            var link = baseUrl is { Length: > 0 } ? $"{baseUrl}/tickets/{ticket.Id}/interview-panels/{panel.Id}/kit/submission" : null;

            var remindedInterviewers = 0;
            foreach (var participant in participants.Where(x => x.InterviewPanelId == panel.Id).OrderBy(x => x.UserId))
            {
                if (submitted.Contains((kit.Id, participant.UserId))) continue;
                if (alreadySent.Contains((panel.Id, participant.UserId, number.Value))) continue;
                if (!users.TryGetValue(participant.UserId, out var interviewer)) continue;

                if (!await RecordAndSend(panel, interviewer, number.Value, nowUtc, BuildInterviewerEmail(interviewer, candidateName, job.Title, panel.ScheduledEnd, number.Value, link)))
                    continue;
                sent++;
                remindedInterviewers++;

                // Mobile inbox: the interviewer is reminded too (never throws).
                if (notificationEvents != null)
                    await notificationEvents.FeedbackDue(interviewer.UserId, ticket.Id, panel.Id, number.Value == FeedbackReminderRules.FinalReminder);

                if (number.Value != FeedbackReminderRules.FinalReminder) continue;
                foreach (var recruiterId in recruitersByJob[job.Id].Distinct().Where(x => x != interviewer.UserId))
                {
                    if (!users.TryGetValue(recruiterId, out var recruiter)) continue;
                    if (job.IsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(recruiterId, job.Id)) continue;
                    await TrySend(recruiter, BuildRecruiterCopy(recruiter, interviewer, candidateName, job.Title, panel.ScheduledEnd, link));
                }
            }

            if (remindedInterviewers > 0 && chatNotifier != null)
                await chatNotifier.Notify(new ChatEvent(ChatEventKindConstants.FeedbackOverdue, ticket.Id, number.Value, remindedInterviewers));
        }

        return sent;
    }

    private static bool IsClosed(StageKindConstants kind)
        => kind is StageKindConstants.Hired or StageKindConstants.Rejected or StageKindConstants.Withdrawn;

    private sealed record Email(string Subject, string Body);

    /// <summary>Saves the idempotency row first, then sends. False when another run got there first, or the send failed (the row is
    /// removed again in that case so the next tick retries).</summary>
    private async Task<bool> RecordAndSend(TenantEntity.InterviewPanel panel, TenantEntity.UserAccount interviewer, int number, DateTime nowUtc, Email email)
    {
        var row = new TenantEntity.FeedbackReminder { InterviewPanelId = panel.Id, UserId = interviewer.UserId, ReminderNumber = number, SentAt = nowUtc };
        TenantContext.FeedbackReminder.Add(row);
        try
        {
            await TenantContext.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            TenantContext.Entry(row).State = EntityState.Detached;
            _logger.LogInformation(ex, "Feedback reminder {Number} for panel {PanelId} and user {UserId} was recorded by another run; skipping.", number, panel.Id, interviewer.UserId);
            return false;
        }

        if (await TrySend(interviewer, email))
            return true;

        TenantContext.FeedbackReminder.Remove(row);
        try
        {
            await TenantContext.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not release feedback reminder {Number} for panel {PanelId} and user {UserId} after a failed send.", number, panel.Id, interviewer.UserId);
            TenantContext.Entry(row).State = EntityState.Detached;
        }
        return false;
    }

    private async Task<bool> TrySend(TenantEntity.UserAccount to, Email email)
    {
        try
        {
            await emailSender.Send(to.Email, email.Subject, email.Body);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Feedback reminder email to user {UserId} failed.", to.UserId);
            return false;
        }
    }

    private static string Date(DateTime value) => value.ToString("MMMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture);

    private static Email BuildInterviewerEmail(TenantEntity.UserAccount interviewer, string candidate, string job, DateTime end, int number, string? link)
    {
        var final = number == FeedbackReminderRules.FinalReminder;
        var lines = new List<string>
        {
            $"Hello {interviewer.FirstName},",
            string.Empty,
            $"Your feedback for {candidate} ({job}) is due. The interview took place on {Date(end)} and no scorecard has been submitted yet.",
        };
        if (final)
            lines.Add("This is the final reminder; the job's recruiter has been copied.");
        lines.Add(string.Empty);
        lines.Add(link == null ? "Please open the candidate in HireHub and submit your scorecard." : $"Submit your scorecard: {link}");
        return new Email(final ? $"Final reminder: feedback due for {candidate}, {job}" : $"Your feedback for {candidate} ({job}) is due", string.Join("\n", lines));
    }

    private static Email BuildRecruiterCopy(TenantEntity.UserAccount recruiter, TenantEntity.UserAccount interviewer, string candidate, string job, DateTime end, string? link)
    {
        var lines = new List<string>
        {
            $"Hello {recruiter.FirstName},",
            string.Empty,
            $"{interviewer.FullName} has not yet submitted interview feedback for {candidate} ({job}). The interview took place on {Date(end)}.",
            "This is a copy of the final reminder sent to them.",
        };
        if (link != null)
        {
            lines.Add(string.Empty);
            lines.Add($"Scorecard: {link}");
        }
        return new Email($"Feedback overdue: {interviewer.FullName} for {candidate}, {job}", string.Join("\n", lines));
    }
}
