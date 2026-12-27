using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Sla.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Email.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Sla.Services;

/// <summary>
/// TIER0-CHUNK18-SPEC.md §7 -- StaleCandidateAlertService.SendDigests. Covers the
/// SlaAlertingEnabled gate (checked independently of, never nested inside,
/// Company.AutomationsEnabled -- Decision 16), the empty-stalled-list no-op, per-RECIPIENT (not
/// per-job) grouping (Decision 6), the inactive-UserAccount/zero-recruiter drop cases
/// (Decision 14), the per-recipient try/catch around IEmailSender.Send, and the AppBaseUrl
/// link/degradation.
/// </summary>
public class StaleCandidateAlertServiceTests : TestBase
{
    private (StaleCandidateAlertService Service, FakeEmailSender Sender) BuildService(string? appBaseUrl = null)
    {
        var sender = new FakeEmailSender();
        var configValues = appBaseUrl == null
            ? new Dictionary<string, string?>()
            : new Dictionary<string, string?> { ["AppBaseUrl"] = appBaseUrl };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(configValues).Build();

        var service = GetService<StaleCandidateAlertService>(GetService<AnalyticsService>(GetJobAuthorizationService()), sender, configuration);
        return (service, sender);
    }

    private void SeedCompany(bool slaAlertingEnabled)
    {
        using var context = OpenTenantContext();
        context.Company.Add(new TenantEntity.Company { Name = "Acme", SlaAlertingEnabled = slaAlertingEnabled });
        context.SaveChanges();
    }

    /// <summary>One stalled ticket: a pipeline with one Active-kind stage (TargetDays = 5), one
    /// job, one candidate/ticket sitting in that stage <paramref name="staleDays"/> days ago
    /// (>= 5 to be stalled) -- the same fixture shape AnalyticsServiceTests already established
    /// for GetTimeInStage's own stalled-ticket tests.</summary>
    private (Guid JobId, Guid TicketId) SeedStalledTicket(string jobTitle = "Staff Engineer", string candidateFirstName = "Ada", int staleDays = 10)
    {
        using var context = OpenTenantContext();

        var pipeline = new TenantEntity.Pipeline { Name = $"pipeline-{Guid.NewGuid():N}" };
        context.Pipeline.Add(pipeline);

        var stage = new TenantEntity.PipelineStage
        {
            PipelineId = pipeline.Id,
            Name = "Screening",
            Ordinal = 0,
            Kind = StageKindConstants.Active,
            Milestone = StageMilestoneConstants.Applied,
            TargetDays = 5,
        };
        context.PipelineStage.Add(stage);

        var job = new TenantEntity.Job { Title = jobTitle, PipelineId = pipeline.Id };
        context.Job.Add(job);

        var candidate = new TenantEntity.Candidate { FirstName = candidateFirstName, LastName = "Lovelace" };
        context.Candidate.Add(candidate);

        var ticket = new TenantEntity.Ticket
        {
            PortalToken = Guid.NewGuid().ToString("N"),
            Title = "t",
            CandidateId = candidate.Id,
            JobId = job.Id,
            CurrentStageId = stage.Id,
            CurrentStageEnteredAt = DateTime.UtcNow.AddDays(-staleDays),
        };
        context.Ticket.Add(ticket);

        context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
        {
            TicketId = ticket.Id,
            FromStageId = null,
            ToStageId = stage.Id,
            OccurredAt = DateTime.UtcNow.AddDays(-staleDays),
            WasSkipped = false,
        });

        context.SaveChanges();

        return (job.Id, ticket.Id);
    }

    private void SeedRecruiter(Guid jobId, string email, bool isActive = true)
    {
        using var context = OpenTenantContext();
        var user = new TenantEntity.UserAccount
        {
            Email = email,
            FirstName = "Rex",
            LastName = "Recruiter",
            IsActive = isActive,
        };
        context.UserAccount.Add(user);
        context.JobRoleActor.Add(new TenantEntity.JobRoleActor
        {
            JobId = jobId,
            JobRole = JobRoleConstants.Recruiter,
            UserId = user.UserId,
        });
        context.SaveChanges();
    }

    [Fact]
    public async Task SendDigests_NoOp_WhenSlaAlertingDisabled()
    {
        SeedCompany(slaAlertingEnabled: false);
        var (jobId, _) = SeedStalledTicket();
        SeedRecruiter(jobId, "recruiter@test.local");

        var (service, sender) = BuildService();
        await service.SendDigests();

        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task SendDigests_NoOp_WhenNoStalledTickets()
    {
        SeedCompany(slaAlertingEnabled: true);
        // No stalled ticket seeded at all -- report.StalledTickets will be empty.

        var (service, sender) = BuildService();
        await service.SendDigests();

        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task SendDigests_AlsoWritesOneStageStalledNotificationPerRecruiter_WithoutCandidateNames()
    {
        SeedCompany(slaAlertingEnabled: true);
        var (jobId, _) = SeedStalledTicket(candidateFirstName: "Ada");
        SeedRecruiter(jobId, "recruiter-one@test.local");
        SeedRecruiter(jobId, "recruiter-two@test.local");
        var events = GetService<Nullref.HireHub.Services.Core.Features.Notification.Services.NotificationEvents>(
            GetService<Nullref.HireHub.Services.Core.Features.Notification.Services.NotificationPublisher>(OpenAdminContext()), GetJobAuthorizationService());
        var service = GetService<StaleCandidateAlertService>(
            GetService<AnalyticsService>(GetJobAuthorizationService()), new FakeEmailSender(), new ConfigurationBuilder().Build(), events);

        await service.SendDigests();

        using var context = OpenTenantContext();
        var rows = context.Notification.ToList();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, x =>
        {
            Assert.Equal(NotificationTypeConstants.StageStalled, x.Type);
            Assert.DoesNotContain("Ada", x.Title + x.Body);
            Assert.StartsWith("1 candidate is", x.Body);
        });
        Assert.Equal(2, rows.Select(x => x.PartyId).Distinct().Count());
    }

    [Fact]
    public async Task SendDigests_TwoRecruitersOnSameJob_BothGetADigest()
    {
        SeedCompany(slaAlertingEnabled: true);
        var (jobId, _) = SeedStalledTicket();
        SeedRecruiter(jobId, "recruiter-one@test.local");
        SeedRecruiter(jobId, "recruiter-two@test.local");

        var (service, sender) = BuildService();
        await service.SendDigests();

        Assert.Equal(2, sender.Sent.Count);
        Assert.Contains(sender.Sent, x => x.ToEmail == "recruiter-one@test.local");
        Assert.Contains(sender.Sent, x => x.ToEmail == "recruiter-two@test.local");
    }

    [Fact]
    public async Task SendDigests_JobWithNoRecruiters_SendsNothingAndDoesNotThrow()
    {
        SeedCompany(slaAlertingEnabled: true);
        SeedStalledTicket();
        // No JobRoleActor rows seeded at all for this job -- Decision 14: silently dropped, no
        // fallback recipient, no exception.

        var (service, sender) = BuildService();
        await service.SendDigests();

        Assert.Empty(sender.Sent);
    }

    /// <summary>Decision 6, the one this session's own spec calls out as easiest to get wrong: a
    /// per-JOB digest would send this recruiter two separate emails (one per job); the correct
    /// per-RECIPIENT shape sends exactly one, containing both.</summary>
    [Fact]
    public async Task SendDigests_RecruiterOnTwoStalledJobs_GetsOneDigestWithBoth()
    {
        SeedCompany(slaAlertingEnabled: true);
        var (jobIdA, _) = SeedStalledTicket(jobTitle: "Job A", candidateFirstName: "Ada");
        var (jobIdB, _) = SeedStalledTicket(jobTitle: "Job B", candidateFirstName: "Bea");

        using (var context = OpenTenantContext())
        {
            var user = new TenantEntity.UserAccount { Email = "both@test.local", FirstName = "Rex", LastName = "Recruiter" };
            context.UserAccount.Add(user);
            context.JobRoleActor.AddRange(
                new TenantEntity.JobRoleActor { JobId = jobIdA, JobRole = JobRoleConstants.Recruiter, UserId = user.UserId },
                new TenantEntity.JobRoleActor { JobId = jobIdB, JobRole = JobRoleConstants.Recruiter, UserId = user.UserId });
            context.SaveChanges();
        }

        var (service, sender) = BuildService();
        await service.SendDigests();

        var sent = Assert.Single(sender.Sent);
        Assert.Equal("both@test.local", sent.ToEmail);
        Assert.Contains("Ada", sent.Body);
        Assert.Contains("Bea", sent.Body);
        Assert.Contains("Job A", sent.Body);
        Assert.Contains("Job B", sent.Body);
    }

    /// <summary>Chunk 52c: a blocked stalled ticket stays in the digest and carries its reason; an unblocked one shows "-".</summary>
    [Fact]
    public async Task SendDigests_ListsABlockedTicketWithItsReason_AndDoesNotDropIt()
    {
        SeedCompany(slaAlertingEnabled: true);
        var (jobId, blockedTicketId) = SeedStalledTicket(jobTitle: "Job A", candidateFirstName: "Ada");
        var (jobIdB, _) = SeedStalledTicket(jobTitle: "Job B", candidateFirstName: "Bea");
        SeedRecruiter(jobId, "recruiter@test.local");
        using (var context = OpenTenantContext())
        {
            var user = context.UserAccount.Single(x => x.Email == "recruiter@test.local");
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobIdB, JobRole = JobRoleConstants.Recruiter, UserId = user.UserId });
            context.Ticket.Single(x => x.Id == blockedTicketId).BlockedReason = "Waiting on the licence check";
            context.SaveChanges();
        }

        var (service, sender) = BuildService();
        await service.SendDigests();

        var sent = Assert.Single(sender.Sent);
        var lines = sent.Body.Split('\n', StringSplitOptions.TrimEntries);
        Assert.Contains("Blocked", lines.Single(x => x.StartsWith("Candidate |")));
        Assert.EndsWith("| BLOCKED: Waiting on the licence check", lines.Single(x => x.StartsWith("Ada Lovelace |")));
        Assert.EndsWith("| -", lines.Single(x => x.StartsWith("Bea Lovelace |")));
    }

    [Fact]
    public async Task SendDigests_InactiveRecruiter_GetsNoEmail()
    {
        SeedCompany(slaAlertingEnabled: true);
        var (jobId, _) = SeedStalledTicket();
        SeedRecruiter(jobId, "inactive@test.local", isActive: false);

        var (service, sender) = BuildService();
        await service.SendDigests();

        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task SendDigests_OneRecipientsSendThrowing_DoesNotStopTheNextRecipientsDigest()
    {
        SeedCompany(slaAlertingEnabled: true);
        var (jobIdA, _) = SeedStalledTicket(jobTitle: "Job A");
        var (jobIdB, _) = SeedStalledTicket(jobTitle: "Job B");
        SeedRecruiter(jobIdA, "poisoned@test.local");
        SeedRecruiter(jobIdB, "healthy@test.local");

        var configuration = new ConfigurationBuilder().Build();
        var sender = new ThrowingEmailSender("poisoned@test.local");
        var service = GetService<StaleCandidateAlertService>(GetService<AnalyticsService>(GetJobAuthorizationService()), sender, configuration);

        // Must not throw out of SendDigests itself -- the poisoned recipient's own send is caught.
        await service.SendDigests();

        Assert.DoesNotContain(sender.Sent, x => x.ToEmail == "poisoned@test.local");
        Assert.Contains(sender.Sent, x => x.ToEmail == "healthy@test.local");
    }

    [Fact]
    public async Task SendDigests_BodyIncludesAppBaseUrlLink_WhenConfigured()
    {
        SeedCompany(slaAlertingEnabled: true);
        var (jobId, ticketId) = SeedStalledTicket();
        SeedRecruiter(jobId, "recruiter@test.local");

        var (service, sender) = BuildService(appBaseUrl: "https://app.example.com");
        await service.SendDigests();

        var sent = Assert.Single(sender.Sent);
        Assert.Contains($"https://app.example.com/tickets/{ticketId}", sent.Body);
    }

    [Fact]
    public async Task SendDigests_BodyDegradesToRawTicketId_WhenAppBaseUrlUnset()
    {
        SeedCompany(slaAlertingEnabled: true);
        var (jobId, ticketId) = SeedStalledTicket();
        SeedRecruiter(jobId, "recruiter@test.local");

        var (service, sender) = BuildService(appBaseUrl: null);
        await service.SendDigests();

        var sent = Assert.Single(sender.Sent);
        Assert.Contains(ticketId.ToString(), sent.Body);
        Assert.DoesNotContain("/tickets/", sent.Body);
    }

    /// <summary>Throws for exactly one configured recipient, recording every other Send call --
    /// simulates one recipient's IEmailSender.Send blowing up without touching the real
    /// LoggingEmailSender's own file-writing behavior (that's LoggingEmailSenderTests' job).</summary>
    private sealed class ThrowingEmailSender(string throwsForEmail) : IEmailSender
    {
        public List<(string ToEmail, string Subject, string Body)> Sent { get; } = [];

        public Task Send(string toEmail, string subject, string body)
        {
            if (toEmail == throwsForEmail)
                throw new InvalidOperationException("Simulated recipient failure (StaleCandidateAlertServiceTests).");

            Sent.Add((toEmail, subject, body));
            return Task.CompletedTask;
        }
    }
}
