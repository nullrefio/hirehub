using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.HireHub.Services.Core.Features.Application.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.JobMatch.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Application.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Tests.Features.CandidateAvailability;
using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.JobMatch;

/// <summary>Arrangement for the job-match tests: the availability base (tenant "acme", candidate nia@example.com signed in, real notification events) plus job builders and the real apply service.</summary>
public abstract class JobMatchTestBase : AvailabilityTestBase
{
    protected CandidateJobMatchService BuildMatches()
    {
        var candidates = GetService<CandidateService>(
            GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());
        var apply = GetService<AnonymousApplicationService>(
            GetService<AuditService>(),
            GetService<ApplicationIntegrityService>(new ConfigurationBuilder().Build()),
            new NoopIdentityVerificationService(NullLogger<NoopIdentityVerificationService>.Instance),
            candidates,
            null,
            BuildEvents());
        return GetService<CandidateJobMatchService>(Session, apply);
    }

    protected JobMatchDigestService BuildDigest() => GetService<JobMatchDigestService>(BuildEvents());

    /// <summary>A job that is open and posted unless the arguments say otherwise. Returns its id.</summary>
    protected Guid SeedJob(
        string title = "ICU RN",
        string? specialty = "ICU",
        string? location = "Dallas, TX",
        DateTime? startDate = null,
        int? weeks = null,
        decimal? pay = null,
        CompensationPeriodConstants? period = null,
        string? shift = null,
        string? employmentType = null,
        bool posted = true,
        bool open = true,
        bool confidential = false,
        string? externalUrl = null,
        DateTime? postedAt = null,
        Guid? recruiter = null)
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var job = new TenantEntity.Job
        {
            Title = title, PipelineId = pipelineId, Specialty = specialty, Location = location, StartDate = startDate, DurationWeeks = weeks, CompensationMax = pay,
            CompensationPeriod = period, Shift = shift, EmploymentType = employmentType, IsPosted = posted, IsOpen = open, IsConfidential = confidential, ExternalUrl = externalUrl,
            PostedAt = postedAt ?? (posted ? DateTime.UtcNow.AddDays(-1) : null), RecruiterUserId = recruiter,
        };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    /// <summary>The candidate row of an email, with or without a resume on file.</summary>
    protected Guid SeedProfile(string email = CandidateEmail, bool resume = true, string first = "Nia", string last = "Nurse")
    {
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate
        {
            FirstName = first, LastName = last, Email = email, Phone = "555-0100",
            ResumeUrl = resume ? Guid.NewGuid().ToString("N") : null, ResumeFileName = resume ? "nia.pdf" : null,
        };
        context.Candidate.Add(candidate);
        context.SaveChanges();
        return candidate.Id;
    }

    protected int TicketCount(Guid jobId)
    {
        using var context = OpenTenantContext();
        return context.Ticket.Count(x => x.JobId == jobId);
    }

    protected static SaveCandidateAvailabilityModel Open() => new() { Windows = [], PreferredStates = [], Specialties = [] };
}
