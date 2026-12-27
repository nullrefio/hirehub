using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Arrangement for the Chunk 66a tests: people with an email, an availability row, Verified licences and assignments, plus jobs with open openings. All dates are relative to <see cref="Now"/> unless a test says it uses the real clock.</summary>
public abstract class SupplyDemandTestBase : TestBase
{
    /// <summary>The clock of the arrangement and of the analytics service built here: 2026-10-29 12:00 UTC. A test of a service that reads the real clock (the candidate list) overrides it with <c>DateTime.UtcNow</c>.</summary>
    protected virtual DateTime Now => new(2026, 10, 29, 12, 0, 0, DateTimeKind.Utc);

    protected DateOnly Today => DateOnly.FromDateTime(Now);

    protected const string StateLicenceName = "State licence (RN, LPN, APRN, MD, DO, PA, PT, OT, SLP)";
    protected const string CompactLicenceName = "Compact (NLC) licence";

    private readonly Dictionary<string, Guid> licenceTypes = new();

    /// <summary>The analytics service with its clock fixed at <see cref="Now"/>.</summary>
    protected sealed class ClockedAnalyticsService(IServiceConfiguration configuration, IJobAuthorizationService jobAuthorization, DateTime now)
        : AnalyticsService(configuration, jobAuthorization)
    {
        protected override DateTime NowUtc() => now;
    }

    protected ClockedAnalyticsService BuildService(DateTime? now = null) => GetService<ClockedAnalyticsService>(GetJobAuthorizationService(), now ?? Now);

    protected Guid Pipeline()
    {
        using var context = OpenTenantContext();
        var pipeline = new TenantEntity.Pipeline { Name = $"pipeline-{Guid.NewGuid():N}" };
        context.Pipeline.Add(pipeline);
        context.SaveChanges();
        return pipeline.Id;
    }

    /// <summary>A job with <paramref name="openings"/> approved, open openings.</summary>
    protected Guid Demand(Guid pipelineId, string? specialty, string? location, int openings, bool confidential = false)
    {
        using var context = OpenTenantContext();
        var job = new TenantEntity.Job { Title = "Staff Nurse", PipelineId = pipelineId, Specialty = specialty, Location = location, IsOpen = true, IsConfidential = confidential };
        context.Job.Add(job);
        for (var i = 0; i < openings; i++)
        {
            context.Opening.Add(new TenantEntity.Opening
            {
                JobId = job.Id, OpeningCode = $"OPN-{Guid.NewGuid():N}"[..20], ApprovalStatus = OpeningApprovalStatusConstants.Approved, OpenedAt = Now.AddDays(-5),
            });
        }

        context.SaveChanges();
        return job.Id;
    }

    /// <summary>A candidate record with this email (a second call with the same email makes a second record of the same person). Returns its id.</summary>
    protected Guid Person(string email, string first = "Pat", string last = "Nurse")
    {
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate { FirstName = first, LastName = last, Email = email };
        context.Candidate.Add(candidate);
        context.SaveChanges();
        return candidate.Id;
    }

    /// <summary>The availability row of the wallet owner <paramref name="email"/> (the party is created when needed): one window from <paramref name="from"/> days to <paramref name="to"/> days after <see cref="Today"/>.</summary>
    protected void Availability(string email, int from, int to, string[]? specialties = null, string[]? preferred = null, DateTime? confirmedAt = null)
    {
        var baseDay = Today;
        using var context = OpenTenantContext();
        context.CandidateAvailability.Add(new TenantEntity.CandidateAvailability
        {
            PartyId = PartyId(context, email),
            Windows = [new TenantEntity.AvailabilityWindow { From = baseDay.AddDays(from), To = baseDay.AddDays(to) }],
            PreferredStates = [.. preferred ?? []],
            Specialties = [.. specialties ?? []],
            ConfirmedAt = confirmedAt ?? Now.AddDays(-2),
        });
        context.SaveChanges();
    }

    protected void Licence(string email, string typeName, string issuingState, int expiresInDays)
    {
        if (!licenceTypes.TryGetValue(typeName, out var typeId))
        {
            using var typeContext = OpenTenantContext();
            var type = new TenantEntity.CredentialType { Name = typeName, Category = CredentialCategoryConstants.License, RequiresIssuingState = true };
            typeContext.CredentialType.Add(type);
            typeContext.SaveChanges();
            licenceTypes[typeName] = typeId = type.Id;
        }

        using var context = OpenTenantContext();
        context.CandidateCredential.Add(new TenantEntity.CandidateCredential
        {
            PartyId = PartyId(context, email), CredentialTypeId = typeId, Status = CandidateCredentialStatusConstants.Verified, IssuingState = issuingState,
            ExpiresOn = Today.AddDays(expiresInDays), DocumentId = Guid.NewGuid(), FileName = "doc.pdf", ContentType = "application/pdf", SizeBytes = 100,
        });
        context.SaveChanges();
    }

    protected void Assignment(Guid candidateId, int startOffset, int endOffset, AssignmentStatusConstants? status = null)
    {
        var baseDay = Today;
        using var context = OpenTenantContext();
        context.Assignment.Add(new TenantEntity.Assignment
        {
            TicketId = Guid.NewGuid(), CandidateId = candidateId, JobId = Guid.NewGuid(), StartDate = baseDay.AddDays(startOffset), EndDate = baseDay.AddDays(endOffset), Status = status,
        });
        context.SaveChanges();
    }

    private static Guid PartyId(TenantDataContextType context, string email)
    {
        var key = email.Trim().ToLowerInvariant();
        var party = context.Party.FirstOrDefault(x => x.CandidateEmail == key);
        if (party == null)
        {
            party = new TenantEntity.Party { CandidateEmail = key };
            context.Party.Add(party);
            context.SaveChanges();
        }

        return party.Id;
    }

    /// <summary>Several bench people with one licence each: e-mail <c>{tag}{i}@bench.test</c>.</summary>
    protected List<string> Bench(int count, string tag, string[] specialties, string licenceType, string licenceState, string[]? preferred = null, int from = 5, int to = 90)
    {
        var emails = new List<string>();
        for (var i = 0; i < count; i++)
        {
            var email = $"{tag}{i}@bench.test";
            Person(email, tag, $"N{i}");
            Availability(email, from, to, specialties, preferred);
            if (licenceType.Length > 0)
                Licence(email, licenceType, licenceState, 300);
            emails.Add(email);
        }

        return emails;
    }
}
