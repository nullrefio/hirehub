using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

/// <summary>
/// Seeding helpers for the Chunk 53a credential-readiness tests, on top of the board-signals world (<see cref="BoardSignalsTestBase.SeedWorld"/>). The clock is
/// <see cref="BoardSignalsTestBase.Now"/> (2026-09-30), so <see cref="Today"/> is the date the signals check against.
/// </summary>
public abstract class CredentialReadinessTestBase : BoardSignalsTestBase
{
    protected static DateOnly Today => DateOnly.FromDateTime(Now);

    protected const string AdaEmail = "ada@candidate.test";

    protected Guid SeedType(string name, int sortOrder = 0)
    {
        using var context = OpenTenantContext();
        var type = new TenantEntity.CredentialType { Name = name, SortOrder = sortOrder, Category = CredentialCategoryConstants.Certification };
        context.CredentialType.Add(type);
        context.SaveChanges();
        return type.Id;
    }

    protected void Require(Guid jobId, Guid typeId, bool isRequired = true)
    {
        using var context = OpenTenantContext();
        context.JobCredentialRequirement.Add(new TenantEntity.JobCredentialRequirement { JobId = jobId, CredentialTypeId = typeId, IsRequired = isRequired });
        context.SaveChanges();
    }

    protected void SetEmail(Guid candidateId, string? email)
    {
        using var context = OpenTenantContext();
        context.Candidate.Single(x => x.Id == candidateId).Email = email;
        context.SaveChanges();
    }

    protected void SetJobDates(Guid jobId, DateTime? start, int? durationWeeks)
    {
        using var context = OpenTenantContext();
        var job = context.Job.Single(x => x.Id == jobId);
        job.StartDate = start;
        job.DurationWeeks = durationWeeks;
        context.SaveChanges();
    }

    /// <summary>Puts a credential in the wallet of <paramref name="email"/> (the party is created when the person has none, keyed by the trimmed lower-case email).</summary>
    protected Guid Give(string email, Guid typeId, CandidateCredentialStatusConstants status = CandidateCredentialStatusConstants.Verified, DateOnly? expiresOn = null)
    {
        using var context = OpenTenantContext();
        var key = email.Trim().ToLowerInvariant();
        var party = context.Party.FirstOrDefault(x => x.CandidateEmail == key);
        if (party == null)
        {
            party = new TenantEntity.Party { CandidateEmail = key };
            context.Party.Add(party);
        }

        var credential = new TenantEntity.CandidateCredential
        {
            PartyId = party.Id, CredentialTypeId = typeId, Status = status, ExpiresOn = expiresOn,
            DocumentId = Guid.NewGuid(), FileName = "doc.pdf", ContentType = "application/pdf", SizeBytes = 100,
        };
        context.CandidateCredential.Add(credential);
        context.SaveChanges();
        return credential.Id;
    }

    /// <summary>A job on the world's pipeline with the given requirements, a candidate with <paramref name="email"/>, and a live ticket. Returns the ticket and job ids.</summary>
    protected (Guid TicketId, Guid JobId, Guid CandidateId) SeedReadyTicket(World world, string? email = AdaEmail, string jobTitle = "Travel RN")
    {
        var jobId = SeedJob(world, title: jobTitle);
        var candidateId = SeedCandidate();
        SetEmail(candidateId, email);
        return (SeedTicket(world, jobId: jobId, candidateId: candidateId), jobId, candidateId);
    }

    protected async Task<CredentialReadinessModel?> ReadinessFor(Guid ticketId)
        => (await SignalsFor(ticketId)).Readiness;
}
