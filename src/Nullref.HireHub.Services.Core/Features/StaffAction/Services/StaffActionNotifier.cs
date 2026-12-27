using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Utilities;
using Nullref.HireHub.Services.Core.Features.StaffAction.Utilities;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.StaffAction.Services;

public interface IStaffActionNotifier
{
    /// <summary>Emails every person who may approve the just-submitted offer a link to approve or reject it. Recipients: active
    /// users holding ApproveOffer, narrowed to the job's per-job Approver actors when it has any, minus the person who submitted
    /// it (the ambient user), minus anyone separation of duties blocks, minus anyone who cannot see a confidential job. The
    /// email names the candidate, job and start date and never the compensation. Returns the number of emails sent; a person
    /// whose email fails is skipped and logged. Throws only for a problem that affects everyone (callers that must not fail wrap it).</summary>
    Task<int> NotifyOfferSubmittedForApproval(Guid offerId);

    /// <summary>Emails the job's Hiring Managers that a candidate is ready for review, with an "Advance to {next stage}" link when
    /// the very next stage is an ordinary one, and an "Open in HireHub" link. Returns the number of emails sent.</summary>
    Task<int> NotifyHiringManagersForReview(Guid ticketId);
}

/// <summary>
/// Sends the two emails of Chunk 51 (plain text, through <see cref="IEmailSender"/>, which redirects everything when
/// <c>Email:DebugRedirectEmail</c> is set). Links are <c>{PublicSiteBaseUrl}/act/{tenant slug}#token=...</c>; the token is in the
/// fragment so it never reaches a server log or a Referer header, and the page only acts on a button press. Each recipient gets
/// their own token (one action, one person). Nothing that needs a permission check to see (compensation) goes into an email.
/// </summary>
[ScopedLifetime]
public class StaffActionNotifier(
    IServiceConfiguration serviceConfiguration,
    AdminDataContextType adminContext,
    IStaffActionTokenService tokenService,
    IJobAuthorizationService jobAuthorizationService,
    IEmailSender emailSender,
    IConfiguration configuration)
    : ServiceBase(serviceConfiguration), IStaffActionNotifier
{
    public async Task<int> NotifyOfferSubmittedForApproval(Guid offerId)
    {
        var offer = await TenantContext.Offer.AsNoTracking().FirstOrDefaultAsync(x => x.Id == offerId);
        if (offer == null || offer.Status != OfferStatusConstants.PendingApproval)
            return 0;

        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == offer.TicketId);
        var job = ticket == null ? null : await TenantContext.Job.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.JobId);
        var candidate = ticket == null ? null : await TenantContext.Candidate.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.CandidateId);
        if (ticket == null || job == null || candidate == null)
            return 0;

        var context = await LoadLinkContext();
        if (context == null)
            return 0;

        // Who holds ApproveOffer: the union of their roles' permissions, computed once for everyone.
        var roleIds = (await TenantContext.Role.AsNoTracking().ToListAsync())
            .Where(x => x.Permissions.Contains(PermissionConstants.ApproveOffer))
            .Select(x => x.Id)
            .ToHashSet();
        var recipients = (await ActiveUsersWithEmail()).Where(x => x.RoleList.Any(roleIds.Contains)).ToList();

        // A job with designated Approvers is routed to them only.
        var designated = await TenantContext.JobRoleActor.AsNoTracking()
            .Where(x => x.JobId == job.Id && x.JobRole == JobRoleConstants.Approver)
            .Select(x => x.UserId)
            .ToListAsync();
        if (designated.Count > 0)
            recipients = recipients.Where(x => designated.Contains(x.UserId)).ToList();

        var submitterId = UserContextService.UserId;
        var scorecardAuthors = await TenantContext.ScorecardSubmission.AsNoTracking()
            .Join(TenantContext.InterviewKit.AsNoTracking(), s => s.InterviewKitId, k => k.Id, (s, k) => new { s.InterviewerUserId, k.InterviewPanelId })
            .Join(TenantContext.InterviewPanel.AsNoTracking().Where(p => p.TicketId == ticket.Id), x => x.InterviewPanelId, p => p.Id, (x, p) => x.InterviewerUserId)
            .Distinct()
            .ToListAsync();
        recipients = recipients.Where(x => x.UserId != submitterId && !scorecardAuthors.Contains(x.UserId)).ToList();

        if (job.IsConfidential)
        {
            var visible = new List<TenantEntity.UserAccount>();
            foreach (var user in recipients)
            {
                if (await jobAuthorizationService.CanViewConfidentialJob(user.UserId, job.Id))
                    visible.Add(user);
            }
            recipients = visible;
        }

        if (recipients.Count == 0)
        {
            _logger.LogWarning("Offer {OfferId} awaits approval but nobody is eligible to receive the approval email.", offerId);
            return 0;
        }

        var candidateName = $"{candidate.FirstName} {candidate.LastName}".Trim();
        var startDate = offer.StartDate == default ? null : offer.StartDate.ToString("MMMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture);

        var sent = 0;
        foreach (var user in Limit(recipients))
        {
            var token = await tokenService.Issue(StaffActionPurposeConstants.OfferDecision, user.UserId, offer.Id);
            var approveLink = StaffActionRules.BuildLink(context.BaseUrl, context.Slug, token, StaffActionDecisionConstants.Approve);
            var rejectLink = StaffActionRules.BuildLink(context.BaseUrl, context.Slug, token, StaffActionDecisionConstants.Reject);

            var lines = new List<string>
            {
                $"Hello {user.FirstName},",
                string.Empty,
                $"An offer is waiting for your approval at {context.CompanyName}.",
                string.Empty,
                $"Candidate: {candidateName}",
                $"Job: {job.Title}",
            };
            if (startDate != null)
                lines.Add($"Planned start date: {startDate}");
            lines.AddRange(
            [
                string.Empty,
                $"Approve: {approveLink}",
                $"Reject: {rejectLink}",
                string.Empty,
                "Each link opens a page where you review the offer, including the compensation, and confirm. Nothing changes until you press the button there.",
                $"The links work once, only for you, and expire in {(int)StaffActionRules.LinkLifetime.TotalHours} hours. Please do not forward this email: the links act as you.",
                $"You can also decide in HireHub: {context.BaseUrl}/approvals",
                string.Empty,
                "If you were not expecting this email, you can ignore it.",
            ]);
            var body = string.Join("\n", lines);

            if (await TrySend(user, $"Offer approval needed: {candidateName}, {job.Title}", body))
                sent++;
        }

        return sent;
    }

    public async Task<int> NotifyHiringManagersForReview(Guid ticketId)
    {
        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticketId);
        var job = ticket == null ? null : await TenantContext.Job.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.JobId);
        var candidate = ticket == null ? null : await TenantContext.Candidate.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.CandidateId);
        if (ticket == null || job == null || candidate == null)
            return 0;

        var context = await LoadLinkContext();
        if (context == null)
            return 0;

        var stages = await TenantContext.PipelineStage.AsNoTracking().Where(x => x.PipelineId == job.PipelineId).ToListAsync();
        var current = stages.FirstOrDefault(x => x.Id == ticket.CurrentStageId);
        var target = StaffActionRules.FindAdvanceTarget(stages, ticket.CurrentStageId);

        var managerIds = await TenantContext.JobRoleActor.AsNoTracking()
            .Where(x => x.JobId == job.Id && x.JobRole == JobRoleConstants.HiringManager)
            .Select(x => x.UserId)
            .Distinct()
            .ToListAsync();
        var managers = (await ActiveUsersWithEmail()).Where(x => managerIds.Contains(x.UserId)).ToList();
        if (managers.Count == 0)
            return 0;

        var candidateName = $"{candidate.FirstName} {candidate.LastName}".Trim();
        var openLink = $"{context.BaseUrl}/tickets/{ticket.Id}";
        var sent = 0;

        foreach (var manager in Limit(managers))
        {
            // The advance link only goes to a manager who could do the same move in the app.
            var canAdvance = target != null && await jobAuthorizationService.HasJobPermission(manager.UserId, job.Id, PermissionConstants.MoveTicketStage);

            var lines = new List<string>
            {
                $"Hello {manager.FirstName},",
                string.Empty,
                $"{candidateName} is ready for your review for {job.Title} at {context.CompanyName}{(current == null ? "." : $" (stage: {current.Name}).")}",
                string.Empty,
            };
            if (canAdvance)
            {
                var token = await tokenService.Issue(StaffActionPurposeConstants.TicketAdvance, manager.UserId, ticket.Id, ticket.CurrentStageId, target!.Id);
                lines.Add($"Advance to {target.Name}: {StaffActionRules.BuildLink(context.BaseUrl, context.Slug, token, StaffActionDecisionConstants.Advance)}");
            }
            lines.Add($"Open in HireHub: {openLink}");
            lines.Add(string.Empty);
            if (canAdvance)
                lines.Add($"The advance link opens a page where you confirm; nothing changes until you press the button there. It works once, only for you, and expires in {(int)StaffActionRules.LinkLifetime.TotalHours} hours. Please do not forward this email: the link acts as you.");
            lines.Add("To reject a candidate, open HireHub: a rejection needs a reason and a message to the candidate.");
            var body = string.Join("\n", lines);

            if (await TrySend(manager, $"Ready for your review: {candidateName}, {job.Title}", body))
                sent++;
        }

        return sent;
    }

    private async Task<List<TenantEntity.UserAccount>> ActiveUsersWithEmail()
        => await TenantContext.UserAccount.AsNoTracking()
            .Where(x => x.IsActive && x.Email != string.Empty)
            .OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ThenBy(x => x.UserId)
            .ToListAsync();

    private List<TenantEntity.UserAccount> Limit(List<TenantEntity.UserAccount> users)
    {
        if (users.Count > StaffActionRules.MaxRecipientsPerEvent)
            _logger.LogWarning("Staff action email limited to {Max} of {Count} recipients.", StaffActionRules.MaxRecipientsPerEvent, users.Count);
        return users.Take(StaffActionRules.MaxRecipientsPerEvent).ToList();
    }

    private async Task<bool> TrySend(TenantEntity.UserAccount user, string subject, string body)
    {
        try
        {
            await emailSender.Send(user.Email, subject, body);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Staff action email to user {UserId} failed.", user.UserId);
            return false;
        }
    }

    private async Task<LinkContext?> LoadLinkContext()
    {
        var baseUrl = configuration["PublicSiteBaseUrl"]?.Trim().TrimEnd('/') ?? string.Empty;
        if (baseUrl.Length == 0)
        {
            _logger.LogWarning("Staff action email not sent for tenant {TenantId}: PublicSiteBaseUrl is not configured.", UserContextService.TenantId);
            return null;
        }

        var slug = await adminContext.Tenant.AsNoTracking()
            .Where(x => x.Id == UserContextService.TenantId)
            .Select(x => x.Slug)
            .FirstOrDefaultAsync();
        if (string.IsNullOrEmpty(slug))
        {
            _logger.LogWarning("Staff action email not sent: tenant {TenantId} has no slug.", UserContextService.TenantId);
            return null;
        }

        var companyName = await TenantContext.Company.AsNoTracking().Select(x => x.Name).FirstOrDefaultAsync();
        return new LinkContext(baseUrl, slug, string.IsNullOrWhiteSpace(companyName) ? "your company" : companyName);
    }

    private sealed record LinkContext(string BaseUrl, string Slug, string CompanyName);
}
