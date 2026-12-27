using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Services;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Integration.Services;
using Nullref.HireHub.Services.Core.Features.Referral.Models;
using Nullref.HireHub.Services.Core.Features.Referral.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Application.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Tests.Features.JobMatch;

namespace Nullref.HireHub.Services.Core.Tests.Features.Referral;

/// <summary>Arrangement for the referral tests: the job-match base (tenant "acme", candidate nia@example.com signed in, real notification events, job builders) plus the referral services and the real career-site apply service with
/// referral tracking switched on.</summary>
public abstract class ReferralTestBase : JobMatchTestBase
{
    protected const string SiteBase = "https://hirehub.test";
    protected const string Applicant = "pat@example.com";

    protected IntegrationCareerSiteLinks Links(bool withBaseUrl = true)
        => GetService<IntegrationCareerSiteLinks>(
            OpenAdminContext(),
            new ConfigurationBuilder().AddInMemoryCollection(withBaseUrl ? new Dictionary<string, string?> { ["PublicSiteBaseUrl"] = SiteBase + "/" } : []).Build());

    protected CandidateReferralService BuildReferrals(bool withBaseUrl = true) => GetService<CandidateReferralService>(Session, Links(withBaseUrl));

    protected ReferralTrackingService BuildTracking() => GetService<ReferralTrackingService>(BuildEvents());

    protected AnonymousApplicationService BuildApply()
    {
        var candidates = GetService<CandidateService>(
            GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());
        return GetService<AnonymousApplicationService>(
            GetService<AuditService>(),
            GetService<ApplicationIntegrityService>(new ConfigurationBuilder().Build()),
            new NoopIdentityVerificationService(NullLogger<NoopIdentityVerificationService>.Instance),
            candidates,
            null,
            BuildEvents(),
            BuildTracking());
    }

    protected Task<TicketModelResult> Apply(Guid jobId, string? code, string email = Applicant, string first = "Pat", string last = "Person")
        => ApplyAsync(jobId, new SubmitApplicationModel { FirstName = first, LastName = last, Email = email, ReferralCode = code, OptOutOfIntegrityChecks = true });

    protected sealed record TicketModelResult(Guid TicketId);

    private async Task<TicketModelResult> ApplyAsync(Guid jobId, SubmitApplicationModel model)
        => new((await BuildApply().Submit(jobId, model)).Id);

    protected async Task<CandidateReferralModel> MakeLink(Guid? jobId = null, string? hint = null)
        => await BuildReferrals().Create(new CreateCandidateReferralModel { JobId = jobId, ReferredEmail = hint });

    protected List<TenantEntity.Referral> Referrals()
    {
        using var context = OpenTenantContext();
        return context.Referral.AsNoTracking().OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToList();
    }

    protected TenantEntity.Referral ReferralOf(string code) => Referrals().Single(x => x.Code == code);

    protected TenantEntity.Ticket TicketRow(Guid ticketId)
    {
        using var context = OpenTenantContext();
        return context.Ticket.AsNoTracking().Single(x => x.Id == ticketId);
    }

    protected string? CandidateSource(string email)
    {
        using var context = OpenTenantContext();
        return context.Candidate.AsNoTracking().Single(x => x.Email == email).Source;
    }

    protected List<TenantEntity.Notification> Updates() => Rows().Where(x => x.Type == NotificationTypeConstants.ReferralUpdate).ToList();

    /// <summary>Moves the ticket to a Hired-kind stage of its job's pipeline.</summary>
    protected void Hire(Guid ticketId)
    {
        var jobId = TicketRow(ticketId).JobId;
        var hired = AddStage(jobId, StageKindConstants.Hired, null, 90);
        MoveTicket(ticketId, hired, DateTime.UtcNow);
    }

    /// <summary>Pretends the referral last changed this many days ago.</summary>
    protected void Age(string code, int daysAgo)
    {
        using var context = OpenTenantContext();
        var row = context.Referral.Single(x => x.Code == code);
        row.StatusChangedAt = DateTime.UtcNow.AddDays(-daysAgo);
        context.SaveChanges();
        serviceConfiguration.TenantContext.ChangeTracker.Clear();
    }
}
