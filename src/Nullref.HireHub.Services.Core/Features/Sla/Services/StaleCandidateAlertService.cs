using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Services;

namespace Nullref.HireHub.Services.Core.Features.Sla.Services;

public interface IStaleCandidateAlertService
{
    /// <summary>One tenant's whole nightly-digest step (TIER0-CHUNK18-SPEC.md §5). Fire-and-
    /// forget: called only from AutomationPollingBackgroundService's own SLA loop, never from a
    /// controller, so no [QueryMethod]/[CommandMethod] and no REST-callable command/query exist
    /// for it (Step 3's own instruction).</summary>
    Task SendDigests();
}

/// <summary>
/// The nightly stalled-candidate SLA digest (FEATURES.md §5.5, TIER0-CHUNK18-SPEC.md §0
/// Decision 15/16). Gated ONLY by Company.SlaAlertingEnabled, checked here and nowhere else -
/// deliberately NOT nested inside, or duplicated from, Company.AutomationsEnabled (the two
/// features are independently toggleable, per the Company entity's own doc comment and Decision
/// 16). AutomationPollingBackgroundService's SLA loop calls SendDigests() unconditionally for
/// every provisioned tenant; this method is the only place that decides whether a tenant actually
/// gets a digest.
///
/// Reuses IAnalyticsService.GetTimeInStage(jobId: null) - tenant-wide, no per-job filtering
/// anywhere in that method (already confirmed against the real implementation) - rather than
/// duplicating its stalled-ticket computation.
///
/// Digests are per-RECIPIENT, not per-job (Decision 6): a recruiter who recruits for two
/// different jobs, each with a stalled ticket, gets exactly one email listing both. A stalled
/// ticket on a job with zero live (IsActive) Recruiter-role JobRoleActor rows is silently dropped
/// - it contributes to no recipient's digest and is never escalated to a fallback recipient
/// (Decision 14). One recipient's IEmailSender.Send throwing is caught here and never stops the
/// next recipient's digest in the same call (mirroring AutomationTriggerService.Fire's own
/// partial-failure posture).
/// </summary>
[ScopedLifetime]
public class StaleCandidateAlertService(
    IServiceConfiguration serviceConfiguration,
    IAnalyticsService analyticsService,
    IEmailSender emailSender,
    IConfiguration configuration,
    INotificationEvents? notificationEvents)
    : ServiceBase(serviceConfiguration), IStaleCandidateAlertService
{
    /// <summary>Without mobile notifications (tests): nothing is written to the notification inbox. DI uses the constructor with the events.</summary>
    public StaleCandidateAlertService(
        IServiceConfiguration serviceConfiguration,
        IAnalyticsService analyticsService,
        IEmailSender emailSender,
        IConfiguration configuration)
        : this(serviceConfiguration, analyticsService, emailSender, configuration, null)
    {
    }

    private const string Subject = "Please Review Stale Applicants!";

    public async Task SendDigests()
    {
        // Step 1: the ONLY gate for this whole feature -- checked before GetTimeInStage or any
        // JobRoleActor/UserAccount query, and never nested inside/combined with
        // Company.AutomationsEnabled (Decision 16).
        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
        if (company?.SlaAlertingEnabled != true)
            return;

        // Step 2/Decision 4: tenant-wide, no job/pipeline filtering.
        var report = await analyticsService.GetTimeInStage(jobId: null);
        if (report.StalledTickets.Count == 0)
            return;

        var ticketsByJob = report.StalledTickets.ToLookup(x => x.JobId);
        var jobIds = ticketsByJob.Select(g => g.Key).ToList();

        // Step 4: every live Recruiter-role actor on any of these jobs, joined to their
        // UserAccount and filtered to IsActive -- a Recruiter row whose UserAccount is inactive
        // (or missing) contributes no recipient.
        var recipients = await (
            from actor in TenantContext.JobRoleActor.AsNoTracking()
            where actor.JobRole == JobRoleConstants.Recruiter && jobIds.Contains(actor.JobId)
            join user in TenantContext.UserAccount.AsNoTracking() on actor.UserId equals user.UserId
            where user.IsActive
            select new { actor.JobId, user.UserId, user.Email, user.FirstName })
            .ToListAsync();

        if (recipients.Count == 0)
            return;

        // Step 5/Decision 6: group by RECIPIENT across every job they recruit for, not by job --
        // a recruiter on two stalled jobs gets one digest with both, never two separate emails.
        var digests = recipients
            .GroupBy(x => x.UserId)
            .Select(group => new
            {
                UserId = group.Key,
                Email = group.First().Email,
                Tickets = group
                    .Select(x => x.JobId)
                    .Distinct()
                    .SelectMany(jobId => ticketsByJob[jobId])
                    .DistinctBy(ticket => ticket.TicketId)
                    .ToList(),
            })
            .Where(digest => digest.Tickets.Count > 0)
            .ToList();

        // Chunk 52c: a blocked ticket is listed with its reason, not left out - the point is to see why it is stuck.
        var stalledTicketIds = report.StalledTickets.Select(x => x.TicketId).ToList();
        var blockedReasons = await TenantContext.Ticket.AsNoTracking()
            .Where(x => stalledTicketIds.Contains(x.Id) && x.BlockedReason != null)
            .Select(x => new { x.Id, x.BlockedReason })
            .ToDictionaryAsync(x => x.Id, x => x.BlockedReason!);

        var appBaseUrl = configuration.GetValue<string>("AppBaseUrl");

        foreach (var digest in digests)
        {
            var body = BuildBody(digest.Tickets, appBaseUrl, blockedReasons);

            // Mobile inbox: one "stalled" notification per recipient, next to the digest email (never throws).
            if (notificationEvents != null)
                await notificationEvents.StalledCandidates(digest.UserId, digest.Tickets.Count);

            // Step 6: one recipient's send failing must never stop the next recipient's digest
            // in the same call -- the same partial-failure posture PollOnce/Fire already apply.
            try
            {
                await emailSender.Send(digest.Email, Subject, body);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "StaleCandidateAlertService.SendDigests: unexpected failure emailing {ToEmail}; continuing with the remaining recipients.",
                    digest.Email);
            }
        }
    }

    /// <summary>Fixed subject/body copy (FEATURES.md §7.5) plus a Candidate/Days-in-Stage/Stage/
    /// Job/link table - the extra Stage column vs. Ashby's own reference table is a deliberate,
    /// already-locked deviation (Decision 11), since one digest can span stages with different
    /// TargetDays. The link degrades to the raw TicketId, never a broken URL, when AppBaseUrl is
    /// unset/empty (Decision 13). Chunk 52c adds a Blocked column: "BLOCKED: {reason}" for a ticket a recruiter marked blocked, "-" otherwise.</summary>
    private static string BuildBody(List<StalledTicketModel> tickets, string? appBaseUrl, Dictionary<Guid, string> blockedReasons)
    {
        var body = new System.Text.StringBuilder();
        body.AppendLine("The applicants listed below have exceeded their stage's own SLA target (TargetDays).");
        body.AppendLine("Please advance or reject each one.");
        body.AppendLine();
        body.AppendLine("Candidate | Days in Current Stage | Stage | Job | Link | Blocked");

        foreach (var ticket in tickets)
        {
            var link = string.IsNullOrEmpty(appBaseUrl)
                ? ticket.TicketId.ToString()
                : $"{appBaseUrl}/tickets/{ticket.TicketId}";

            var blocked = blockedReasons.TryGetValue(ticket.TicketId, out var reason) ? $"BLOCKED: {reason}" : "-";
            body.AppendLine($"{ticket.CandidateDisplayName} | {ticket.DaysInStage} | {ticket.StageName} | {ticket.JobTitle} | {link} | {blocked}");
        }

        return body.ToString();
    }
}
