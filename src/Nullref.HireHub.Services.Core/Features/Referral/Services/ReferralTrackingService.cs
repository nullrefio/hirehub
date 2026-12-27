using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using Nullref.HireHub.Services.Core.Features.Referral.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Referral.Services;

/// <summary>A referral link that is valid for this application (it exists, is not expired, fits the job and is not the applicant's own). Opaque to the caller: hand it back to <see cref="IReferralTrackingService.Attach"/>.</summary>
public sealed record ReferralMatch(Guid ReferralId);

public interface IReferralTrackingService
{
    /// <summary>Is <paramref name="code"/> a usable referral for this applicant and job? Null when the code is missing, malformed or unknown, the link expired, the link is for a different job, or the applicant is the referrer
    /// (the same email, which is the self-referral rule). The caller never learns which, and nothing is written. Never throws: a referral problem must not stop an application.</summary>
    Task<ReferralMatch?> Match(string? code, Guid jobId, string? applicantEmail);

    /// <summary>Ties the created application to the referral (status Applied, the ticket's source "Referral") and tells the referrer. A link that already led to another applicant stays theirs and the new applicant gets a row of their
    /// own (same referrer and job, a new code). A ticket belongs to at most one referral. Never throws.</summary>
    Task Attach(ReferralMatch match, Guid ticketId);

    /// <summary>Somebody opened a link (the career site saw <c>?ref=</c>): Created becomes Opened. Anything else (unknown code, a link that moved on) is silently ignored. Never throws.</summary>
    Task RecordOpened(string? code);

    /// <summary>The idempotent sweep: an Applied referral whose ticket reached a Hired-kind stage becomes Hired (the referrer is told), and a link nobody used for <see cref="ExpireAfterDays"/> days becomes Expired. Safe to run
    /// as often as wanted. Returns how many rows changed.</summary>
    Task<int> Reconcile(DateTime nowUtc);
}

/// <summary>
/// What happens to a referral link after it is shared (MOBILE-APP-PLAN.md section 11 phase 3): opened on the career site, used by an application, hired, expired. The anonymous apply calls <see cref="Match"/> before it creates the
/// ticket (to label the source) and <see cref="Attach"/> after; the career site calls <see cref="RecordOpened"/>; a background sweep calls <see cref="Reconcile"/>. Hired is found by that sweep, not hooked into every place a ticket
/// can move, so any move path (staff, automation, bulk) is covered and a repeat is a no-op.
/// </summary>
[ScopedLifetime]
public class ReferralTrackingService(IServiceConfiguration serviceConfiguration, INotificationEvents notificationEvents)
    : ServiceBase(serviceConfiguration), IReferralTrackingService
{
    /// <summary>The <c>Ticket.Source</c> (and the new candidate's source) of an application that came through a referral link; the same word the staff "Refer" action already uses.</summary>
    public const string ReferralSource = "Referral";

    /// <summary>A link nobody applied through is Expired after this many days without a change.</summary>
    public const int ExpireAfterDays = 90;

    private const int MaxPerSweep = 500;

    public async Task<ReferralMatch?> Match(string? code, Guid jobId, string? applicantEmail)
    {
        try
        {
            var normalized = ReferralCodes.Normalize(code);
            if (normalized == null)
                return null;

            var referral = await TenantContext.Referral.AsNoTracking()
                .Where(x => x.Code == normalized)
                .Select(x => new { x.Id, x.JobId, x.Status, ReferrerEmail = x.ReferrerParty!.CandidateEmail })
                .FirstOrDefaultAsync();
            if (referral == null || referral.Status == ReferralStatusConstants.Expired)
                return null;
            if (referral.JobId != null && referral.JobId != jobId)
                return null;

            var applicant = applicantEmail?.Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(applicant) && string.Equals(applicant, referral.ReferrerEmail, StringComparison.OrdinalIgnoreCase))
                return null;

            return new ReferralMatch(referral.Id);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Matching a referral code failed; the application goes ahead without it.");
            return null;
        }
    }

    public async Task Attach(ReferralMatch match, Guid ticketId)
    {
        try
        {
            if (await TenantContext.Referral.AnyAsync(x => x.TicketId == ticketId))
                return;

            var referral = await TenantContext.Referral.FirstOrDefaultAsync(x => x.Id == match.ReferralId);
            var ticket = await TenantContext.Ticket.FirstOrDefaultAsync(x => x.Id == ticketId);
            if (referral == null || ticket == null)
                return;

            var now = DateTime.UtcNow;
            var target = referral;
            if (referral.TicketId != null)
            {
                // The link already brought somebody: this applicant is a new row of the same referrer.
                target = new TenantEntity.Referral
                {
                    ReferrerPartyId = referral.ReferrerPartyId,
                    JobId = referral.JobId,
                    Code = await NewUniqueCode(),
                    CreatedAt = now,
                };
                TenantContext.Referral.Add(target);
            }

            target.TicketId = ticketId;
            target.Status = ReferralStatusConstants.Applied;
            target.StatusChangedAt = now;
            ticket.Source = ReferralSource;
            await TenantContext.SaveChangesAsync();

            await notificationEvents.ReferralUpdated(target.Id);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Attaching referral {ReferralId} to ticket {TicketId} failed; the application is unaffected.", match.ReferralId, ticketId);
            TenantContext.ChangeTracker.Clear();
        }
    }

    public async Task RecordOpened(string? code)
    {
        try
        {
            var normalized = ReferralCodes.Normalize(code);
            if (normalized == null)
                return;

            var referral = await TenantContext.Referral.FirstOrDefaultAsync(x => x.Code == normalized && x.Status == ReferralStatusConstants.Created);
            if (referral == null)
                return;

            referral.Status = ReferralStatusConstants.Opened;
            referral.StatusChangedAt = DateTime.UtcNow;
            await TenantContext.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Recording a referral link visit failed.");
            TenantContext.ChangeTracker.Clear();
        }
    }

    public async Task<int> Reconcile(DateTime nowUtc)
    {
        var changed = 0;

        var hired = await TenantContext.Referral
            .Where(x => x.Status == ReferralStatusConstants.Applied && x.TicketId != null && x.Ticket!.CurrentStage!.Kind == StageKindConstants.Hired)
            .OrderBy(x => x.Id)
            .Take(MaxPerSweep)
            .ToListAsync();
        foreach (var referral in hired)
        {
            referral.Status = ReferralStatusConstants.Hired;
            referral.StatusChangedAt = nowUtc;
        }

        var cutoff = nowUtc.AddDays(-ExpireAfterDays);
        var stale = await TenantContext.Referral
            .Where(x => x.TicketId == null && (x.Status == ReferralStatusConstants.Created || x.Status == ReferralStatusConstants.Opened) && x.StatusChangedAt < cutoff)
            .OrderBy(x => x.Id)
            .Take(MaxPerSweep)
            .ToListAsync();
        foreach (var referral in stale)
        {
            referral.Status = ReferralStatusConstants.Expired;
            referral.StatusChangedAt = nowUtc;
        }

        changed = hired.Count + stale.Count;
        if (changed == 0)
            return 0;

        await TenantContext.SaveChangesAsync();

        // After the save, so a repeat run finds nothing left to announce.
        foreach (var referral in hired)
            await notificationEvents.ReferralUpdated(referral.Id);

        return changed;
    }

    private async Task<string> NewUniqueCode()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var code = ReferralCodes.Generate();
            if (!await TenantContext.Referral.AnyAsync(x => x.Code == code))
                return code;
        }

        throw new InvalidOperationException("No free referral code could be drawn.");
    }
}

public interface IPublicReferralService
{
    /// <summary>The anonymous "this link was opened" signal from the public career site. Always succeeds and says nothing about whether the code exists.</summary>
    [CommandMethod]
    Task RecordOpened(string code);
}

/// <summary>The anonymous face of <see cref="IReferralTrackingService.RecordOpened"/> (the controller only speaks to the mediator).</summary>
[ScopedLifetime]
public class PublicReferralService(IServiceConfiguration serviceConfiguration, IReferralTrackingService tracking)
    : ServiceBase(serviceConfiguration), IPublicReferralService
{
    public Task RecordOpened(string code) => tracking.RecordOpened(code);
}
