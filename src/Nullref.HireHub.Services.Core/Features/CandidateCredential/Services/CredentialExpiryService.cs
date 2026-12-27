using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Utilities;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

/// <summary>What one expiry run did.</summary>
/// <param name="RemindersSent">Credentials whose reminder was raised (an in-app notification row, pushed by the dispatcher when the candidate has push on).</param>
/// <param name="EmailsSent">Of those, how many also went out as an email because the candidate has no push available.</param>
/// <param name="RecruiterDigests">Recruiter digest notifications written.</param>
public sealed record CredentialExpiryRun(int RemindersSent, int EmailsSent, int RecruiterDigests);

public interface ICredentialExpiryService
{
    /// <summary>The daily credential-expiry job for the ambient tenant (MOBILE-APP-PLAN.md section 6.3): reminds candidates (push, plus email when push is not available) as the days left reach
    /// the schedule of the credential's type, and tells the recruiters of the candidates' active applications with one digest push. Idempotent: <c>LastReminderDays</c> records the threshold
    /// last sent for the current expiry date, so running it again (or twice a day, or after a restart) sends nothing new. Not exposed as a command.</summary>
    Task<CredentialExpiryRun> SendDueReminders();

    /// <summary>The same with "today" passed in, so the schedule is testable.</summary>
    Task<CredentialExpiryRun> SendDueRemindersOn(DateOnly today);

    /// <summary>Chunk 53b, the radar's "Send renewal reminder": sends one credential's candidate the same reminder the daily job sends (an in-app notification, pushed when the candidate has push, plus the same
    /// e-mail when they have no push device and have not switched e-mail off) right now, and records <c>LastReminderAt</c>. It leaves <c>LastReminderDays</c> alone, so the automatic schedule is not
    /// disturbed. Refused (422) for a credential with no expiry date, a rejected one, one a newer upload has replaced, or one the candidate was reminded about in the last
    /// <see cref="CredentialExpiryService.ManualReminderCooldownHours"/> hours (by the schedule or by a recruiter); an unknown id is a 404. Needs EditCandidates (the controller's gate).</summary>
    [CommandMethod]
    Task<RenewalReminderResultModel> SendRenewalReminder(Guid credentialId);

    /// <summary>The same with "today" and the clock passed in, so the cooldown and the days-left wording are testable.</summary>
    Task<RenewalReminderResultModel> SendRenewalReminderOn(DateOnly today, DateTime nowUtc, Guid credentialId);
}

/// <summary>
/// The work behind RestApi's <c>CredentialExpiryBackgroundService</c>. A credential is due when it has an expiry date, is not rejected and is not superseded by a newer credential of the same type, and the
/// days left have reached a threshold of its type's reminder schedule that has not been sent yet for this expiry date; a credential that expired more than
/// <see cref="CredentialExpiry.GraceDaysAfterExpiry"/> days ago is not nagged about. A renewal that is uploaded as a new credential of the same type, or an edit of the expiry date, stops or restarts the reminders by
/// itself. The notification copy carries only the document type and the day count.
/// </summary>
[ScopedLifetime]
public class CredentialExpiryService(
    IServiceConfiguration serviceConfiguration,
    INotificationEvents notificationEvents,
    AdminDataContextType adminContext,
    IEmailSender emailSender,
    IConfiguration configuration)
    : ServiceBase(serviceConfiguration), ICredentialExpiryService
{
    private const int MaxPerRun = 500;

    /// <summary>A candidate is not reminded about the same document twice within this many hours, by the schedule and recruiters together.</summary>
    public const int ManualReminderCooldownHours = 24;

    public Task<CredentialExpiryRun> SendDueReminders() => SendDueRemindersOn(CredentialMapping.TodayUtc());

    public async Task<CredentialExpiryRun> SendDueRemindersOn(DateOnly today)
    {
        var types = await TenantContext.CredentialType.AsNoTracking().Where(x => x.IsActive).Select(x => new { x.Id, x.ReminderDays }).ToListAsync();
        var largest = types.SelectMany(x => x.ReminderDays).DefaultIfEmpty(0).Max();
        var activeTypes = types.Select(x => x.Id).ToList();
        var earliest = today.AddDays(-CredentialExpiry.GraceDaysAfterExpiry);
        var latest = today.AddDays(largest);

        var candidates = await TenantContext.CandidateCredential
            .Include(x => x.CredentialType)
            .Include(x => x.Party)
            .Where(x => x.ExpiresOn != null && x.ExpiresOn >= earliest && x.ExpiresOn <= latest
                && x.Status != CandidateCredentialStatusConstants.Rejected && activeTypes.Contains(x.CredentialTypeId))
            .OrderBy(x => x.ExpiresOn)
            .Take(MaxPerRun)
            .ToListAsync();

        var now = DateTime.UtcNow;
        var reminders = 0;
        var emails = 0;
        var perRecruiter = new Dictionary<Guid, int>();
        var emailContext = new Lazy<Task<(string BaseUrl, string Slug, string Company)>>(LoadEmailContext);

        foreach (var credential in candidates)
        {
            try
            {
                var daysLeft = CredentialExpiry.DaysUntil(credential.ExpiresOn, today)!.Value;
                var due = CredentialExpiry.DueThreshold(credential.CredentialType!.ReminderDays, daysLeft);
                if (due == null || (credential.LastReminderDays != null && credential.LastReminderDays <= due))
                    continue;

                if (await IsSuperseded(credential))
                    continue;

                // Record first, then raise: a crash in between loses one reminder, never repeats one.
                credential.LastReminderDays = due;
                credential.LastReminderAt = now;
                await TenantContext.SaveChangesAsync();

                await notificationEvents.CredentialExpiring(credential.Id, daysLeft);
                reminders++;

                if (await SendEmailIfNoPush(credential, daysLeft, emailContext))
                    emails++;

                foreach (var recruiterId in await RecruitersOf(credential.Party?.CandidateEmail))
                    perRecruiter[recruiterId] = perRecruiter.GetValueOrDefault(recruiterId) + 1;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "The expiry reminder for credential {CredentialId} failed; it is retried on the next run.", credential.Id);
                TenantContext.ChangeTracker.Clear();
            }
        }

        var digests = 0;
        foreach (var (recruiterId, count) in perRecruiter)
        {
            await notificationEvents.CredentialsExpiringDigest(recruiterId, count);
            digests++;
        }

        return new CredentialExpiryRun(reminders, emails, digests);
    }

    public Task<RenewalReminderResultModel> SendRenewalReminder(Guid credentialId) => SendRenewalReminderOn(CredentialMapping.TodayUtc(), DateTime.UtcNow, credentialId);

    public async Task<RenewalReminderResultModel> SendRenewalReminderOn(DateOnly today, DateTime nowUtc, Guid credentialId)
    {
        var credential = await TenantContext.CandidateCredential
            .Include(x => x.CredentialType)
            .Include(x => x.Party)
            .FirstOrDefaultAsync(x => x.Id == credentialId)
            ?? throw new EntityNotFoundException(nameof(SendRenewalReminder));

        if (credential.ExpiresOn == null)
            throw new CodedUnprocessableException("no_expiry", "This document has no expiry date, so there is nothing to renew.");
        if (credential.Status == CandidateCredentialStatusConstants.Rejected)
            throw new CodedUnprocessableException("rejected", "This document was rejected; the candidate has already been asked to upload it again.");
        if (string.IsNullOrWhiteSpace(credential.Party?.CandidateEmail))
            throw new CodedUnprocessableException("no_email", "The candidate has no email address to send the reminder to.");
        if (await IsSuperseded(credential))
            throw new CodedUnprocessableException("already_renewed", "A newer document of this type has been uploaded, so this one needs no reminder.");
        if (credential.LastReminderAt is { } last && nowUtc - last < TimeSpan.FromHours(ManualReminderCooldownHours))
            throw new CodedUnprocessableException("reminded_recently", "The candidate was reminded about this document in the last 24 hours.");

        var daysLeft = CredentialExpiry.DaysUntil(credential.ExpiresOn, today)!.Value;

        // Record first, then raise: a crash in between loses one reminder, never repeats one (as in the daily run).
        credential.LastReminderAt = nowUtc;
        await TenantContext.SaveChangesAsync();

        await notificationEvents.CredentialExpiring(credential.Id, daysLeft);
        var emailSent = await SendEmailIfNoPush(credential, daysLeft, new Lazy<Task<(string BaseUrl, string Slug, string Company)>>(LoadEmailContext));

        return new RenewalReminderResultModel { CredentialId = credential.Id, LastReminderAt = nowUtc, EmailSent = emailSent };
    }

    /// <summary>A renewal uploaded as a new credential of the same type (a later expiry date) replaces this one for reminder purposes.</summary>
    private Task<bool> IsSuperseded(TenantEntity.CandidateCredential credential)
        => TenantContext.CandidateCredential.AsNoTracking().AnyAsync(x => x.PartyId == credential.PartyId && x.CredentialTypeId == credential.CredentialTypeId
            && x.Id != credential.Id && x.Status != CandidateCredentialStatusConstants.Rejected && (x.ExpiresOn == null || x.ExpiresOn > credential.ExpiresOn));

    /// <summary>The active recruiters on the candidate's open applications: the job's recruiter and the ticket's assignee.</summary>
    private async Task<List<Guid>> RecruitersOf(string? candidateEmail)
    {
        if (string.IsNullOrWhiteSpace(candidateEmail))
            return [];

        var email = candidateEmail.Trim().ToLowerInvariant();
        var rows = await TenantContext.Ticket.AsNoTracking()
            .Where(t => t.Candidate!.Email != null && t.Candidate.Email.ToLower() == email && t.CurrentStage!.Kind == StageKindConstants.Active)
            .Select(t => new { t.AssignedToUserId, JobRecruiter = t.Job!.RecruiterUserId })
            .Take(50)
            .ToListAsync();
        var ids = rows.SelectMany(x => new[] { x.AssignedToUserId, x.JobRecruiter }).Where(x => x != null && x != Guid.Empty).Select(x => x!.Value).Distinct().ToList();
        if (ids.Count == 0)
            return [];

        return await TenantContext.UserAccount.AsNoTracking().Where(x => x.IsActive && ids.Contains(x.UserId)).Select(x => x.UserId).ToListAsync();
    }

    private async Task<bool> SendEmailIfNoPush(TenantEntity.CandidateCredential credential, int daysLeft, Lazy<Task<(string BaseUrl, string Slug, string Company)>> emailContext)
    {
        var email = credential.Party?.CandidateEmail;
        if (string.IsNullOrWhiteSpace(email))
            return false;

        var emailOff = await TenantContext.NotificationPreference.AsNoTracking()
            .AnyAsync(x => x.PartyId == credential.PartyId && x.Type == NotificationTypeConstants.DocumentExpiring && !x.EmailEnabled);
        if (emailOff || await PushAvailability.HasPushDevice(TenantContext, credential.PartyId, NotificationTypeConstants.DocumentExpiring))
            return false;

        var (baseUrl, slug, company) = await emailContext.Value;
        var typeName = credential.CredentialType!.Name;
        var when = daysLeft switch
        {
            < 0 => "has expired",
            0 => "expires today",
            1 => "expires tomorrow",
            _ => $"expires in {daysLeft.ToString(CultureInfo.InvariantCulture)} days",
        };
        var link = baseUrl.Length == 0 || string.IsNullOrEmpty(slug) ? string.Empty : $"{Environment.NewLine}{Environment.NewLine}Sign in here to upload the new one:{Environment.NewLine}{baseUrl}/careers/{slug}/my";
        var body = $"Hello,{Environment.NewLine}{Environment.NewLine}Your {typeName} on file with {company} {when} ({credential.ExpiresOn:yyyy-MM-dd}). Please upload the renewed document so your applications are not held up.{link}";

        await emailSender.Send(email, $"{company}: your {typeName} {when}", body);
        return true;
    }

    private async Task<(string BaseUrl, string Slug, string Company)> LoadEmailContext()
    {
        var baseUrl = configuration["PublicSiteBaseUrl"]?.Trim().TrimEnd('/') ?? string.Empty;
        var slug = await adminContext.Tenant.AsNoTracking().Where(x => x.Id == UserContextService.TenantId).Select(x => x.Slug).FirstOrDefaultAsync() ?? string.Empty;
        var company = await TenantContext.Company.AsNoTracking().Select(x => x.Name).FirstOrDefaultAsync();
        return (baseUrl, slug, string.IsNullOrWhiteSpace(company) ? "the agency" : company);
    }
}
