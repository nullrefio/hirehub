using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Models;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.ApplicationIntegrity.Services;

/// <summary>TIER0-CHUNK22-SPEC.md §6/§11 — SpamBlocklistEntry CRUD, IsBlocklisted's three
/// match types, and EvaluateHeuristics' four soft-flag heuristics (Decision 4 Tier 2 / Decision
/// 5), including the first-match-wins short-circuit (§6's own "easiest place to get this session
/// wrong" callout).</summary>
public class ApplicationIntegrityServiceTests : TestBase
{
    private static IConfiguration BuildConfiguration(Dictionary<string, string?>? overrides = null)
        => new ConfigurationBuilder().AddInMemoryCollection(overrides ?? []).Build();

    private ApplicationIntegrityService BuildService(Dictionary<string, string?>? configOverrides = null)
        => GetService<ApplicationIntegrityService>(BuildConfiguration(configOverrides));

    private Guid CreateJob()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    private Guid CreateCandidate(string? email = null, string? phone = null)
    {
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate { FirstName = "Test", LastName = "Candidate", Email = email, Phone = phone };
        context.Candidate.Add(candidate);
        context.SaveChanges();
        return candidate.Id;
    }

    private void CreateTicket(Guid candidateId, Guid jobId)
        => GetTicketService().Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId })
            .GetAwaiter().GetResult();

    // ---- Blocklist CRUD ----

    [Fact]
    public async Task AddBlocklistEntry_RoundTripsThroughListAndRemove()
    {
        var service = BuildService();
        var userId = Guid.NewGuid();
        SignInAs(userId);

        var added = await service.AddBlocklistEntry(new SaveSpamBlocklistEntryModel
        {
            Type = SpamBlocklistEntryTypeConstants.Email,
            Value = "Spammer@Example.com",
            Notes = "reported by support",
        });

        Assert.Equal("spammer@example.com", added.Value); // normalized to lowercase at write time
        Assert.Equal(userId, added.AddedByUserId);

        var listed = (await service.ListBlocklistEntries()).Items;
        Assert.Single(listed);

        await service.RemoveBlocklistEntry(added.Id);
        Assert.Empty((await service.ListBlocklistEntries()).Items);
    }

    [Fact]
    public async Task AddBlocklistEntry_RejectsADuplicateTypeAndValue()
    {
        var service = BuildService();

        await service.AddBlocklistEntry(new SaveSpamBlocklistEntryModel { Type = SpamBlocklistEntryTypeConstants.IpAddress, Value = "10.0.0.1" });

        // Same value, different case -- still a duplicate once normalized.
        await Assert.ThrowsAsync<DuplicateSpamBlocklistEntryException>(
            () => service.AddBlocklistEntry(new SaveSpamBlocklistEntryModel { Type = SpamBlocklistEntryTypeConstants.IpAddress, Value = "10.0.0.1" }));
    }

    [Fact]
    public async Task AddBlocklistEntry_AllowsTheSameValueUnderADifferentType()
    {
        var service = BuildService();

        await service.AddBlocklistEntry(new SaveSpamBlocklistEntryModel { Type = SpamBlocklistEntryTypeConstants.Email, Value = "same@value.com" });

        // Same string, but a different Type -- not a duplicate of the (Type, Value) pair.
        var second = await service.AddBlocklistEntry(new SaveSpamBlocklistEntryModel { Type = SpamBlocklistEntryTypeConstants.EmailDomain, Value = "same@value.com" });
        Assert.NotNull(second);
    }

    [Fact]
    public async Task RemoveBlocklistEntry_ThrowsForAnUnknownId()
        => await Assert.ThrowsAnyAsync<Exception>(() => BuildService().RemoveBlocklistEntry(Guid.NewGuid()));

    // ---- IsBlocklisted ----

    [Fact]
    public async Task IsBlocklisted_MatchesAnEmailEntry_CaseInsensitively()
    {
        var service = BuildService();
        await service.AddBlocklistEntry(new SaveSpamBlocklistEntryModel { Type = SpamBlocklistEntryTypeConstants.Email, Value = "blocked@evil.com" });

        Assert.True(await service.IsBlocklisted("Blocked@Evil.com", "203.0.113.5"));
    }

    [Fact]
    public async Task IsBlocklisted_MatchesAnEmailDomainEntry_CaseInsensitively()
    {
        var service = BuildService();
        await service.AddBlocklistEntry(new SaveSpamBlocklistEntryModel { Type = SpamBlocklistEntryTypeConstants.EmailDomain, Value = "evil.com" });

        Assert.True(await service.IsBlocklisted("someone@Evil.COM", "203.0.113.5"));
    }

    [Fact]
    public async Task IsBlocklisted_MatchesAnIpAddressEntry()
    {
        var service = BuildService();
        await service.AddBlocklistEntry(new SaveSpamBlocklistEntryModel { Type = SpamBlocklistEntryTypeConstants.IpAddress, Value = "203.0.113.5" });

        Assert.True(await service.IsBlocklisted("nobody@example.com", "203.0.113.5"));
    }

    [Fact]
    public async Task IsBlocklisted_ReturnsFalse_WhenNothingMatches()
    {
        var service = BuildService();
        await service.AddBlocklistEntry(new SaveSpamBlocklistEntryModel { Type = SpamBlocklistEntryTypeConstants.Email, Value = "blocked@evil.com" });

        Assert.False(await service.IsBlocklisted("clean@good.com", "198.51.100.1"));
    }

    // ---- EvaluateHeuristics ----

    [Fact]
    public async Task EvaluateHeuristics_ReturnsNull_WhenNothingCrossesAThreshold()
    {
        var service = BuildService();
        var candidateId = CreateCandidate(email: "unique-person@example.com");

        var result = await service.EvaluateHeuristics(candidateId, Guid.NewGuid(), "unique-person@example.com", phone: null, ipAddress: "198.51.100.1");

        Assert.Null(result);
    }

    [Fact]
    public async Task EvaluateHeuristics_FlagsIpVelocity_AtTheConfiguredThreshold()
    {
        var service = BuildService(new Dictionary<string, string?> { ["ApplicationIntegrityIpVelocityThreshold"] = "3" });
        var auditService = GetService<AuditService>();
        userContext.IpAddress = "203.0.113.9";

        for (var i = 0; i < 3; i++)
            await auditService.Log(AuditSubjectTypeConstants.Ticket, Guid.NewGuid(), AuditActionConstants.Create, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        var candidateId = CreateCandidate();
        var result = await service.EvaluateHeuristics(candidateId, Guid.NewGuid(), email: null, phone: null, ipAddress: "203.0.113.9");

        Assert.NotNull(result);
        Assert.Contains("IP address", result);
    }

    [Fact]
    public async Task EvaluateHeuristics_DoesNotFlagIpVelocity_BelowTheThresholdOrFromADifferentIp()
    {
        var service = BuildService(new Dictionary<string, string?> { ["ApplicationIntegrityIpVelocityThreshold"] = "3" });
        var auditService = GetService<AuditService>();
        userContext.IpAddress = "203.0.113.9";

        // Only two -- one below the threshold of three.
        await auditService.Log(AuditSubjectTypeConstants.Ticket, Guid.NewGuid(), AuditActionConstants.Create, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        await auditService.Log(AuditSubjectTypeConstants.Ticket, Guid.NewGuid(), AuditActionConstants.Create, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        var candidateId = CreateCandidate();
        Assert.Null(await service.EvaluateHeuristics(candidateId, Guid.NewGuid(), email: null, phone: null, ipAddress: "203.0.113.9"));

        // Three from a DIFFERENT IP shouldn't count toward "203.0.113.9"'s own velocity.
        userContext.IpAddress = "198.51.100.50";
        await auditService.Log(AuditSubjectTypeConstants.Ticket, Guid.NewGuid(), AuditActionConstants.Create, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        Assert.Null(await service.EvaluateHeuristics(candidateId, Guid.NewGuid(), email: null, phone: null, ipAddress: "203.0.113.9"));
    }

    [Fact]
    public async Task EvaluateHeuristics_FlagsEmailDomainVelocity_AtTheConfiguredThreshold()
    {
        var service = BuildService(new Dictionary<string, string?> { ["ApplicationIntegrityEmailDomainVelocityThreshold"] = "3" });
        var jobId = CreateJob();

        for (var i = 0; i < 3; i++)
        {
            var candidateId = CreateCandidate(email: $"person{i}@sharedcorp.com");
            CreateTicket(candidateId, jobId);
        }

        var newCandidateId = CreateCandidate(email: "person4@sharedcorp.com");
        var result = await service.EvaluateHeuristics(newCandidateId, jobId, "person4@sharedcorp.com", phone: null, ipAddress: "198.51.100.1");

        Assert.NotNull(result);
        Assert.Contains("sharedcorp.com", result);
    }

    [Fact]
    public async Task EvaluateHeuristics_FlagsCrossJobDuplicate_AtTheConfiguredThreshold()
    {
        var service = BuildService(); // default ApplicationIntegrityCrossJobDuplicateThreshold = 3
        var candidateId = CreateCandidate(email: "busy-applicant@example.com");

        CreateTicket(candidateId, CreateJob());
        CreateTicket(candidateId, CreateJob());
        CreateTicket(candidateId, CreateJob());

        var result = await service.EvaluateHeuristics(candidateId, CreateJob(), "busy-applicant@example.com", phone: null, ipAddress: "198.51.100.1");

        Assert.NotNull(result);
        Assert.Contains("distinct jobs", result);
    }

    [Fact]
    public async Task EvaluateHeuristics_DoesNotFlagCrossJobDuplicate_BelowTheThreshold()
    {
        var service = BuildService(); // default threshold = 3
        var candidateId = CreateCandidate(email: "casual-applicant@example.com");

        CreateTicket(candidateId, CreateJob());

        var result = await service.EvaluateHeuristics(candidateId, CreateJob(), "casual-applicant@example.com", phone: null, ipAddress: "198.51.100.1");

        Assert.Null(result);
    }

    [Fact]
    public async Task EvaluateHeuristics_FlagsPhoneReuse_OnADifferentCandidateRecord()
    {
        var service = BuildService();
        CreateCandidate(phone: "555-0100");
        var newCandidateId = CreateCandidate();

        var result = await service.EvaluateHeuristics(newCandidateId, Guid.NewGuid(), email: null, phone: "555-0100", ipAddress: "198.51.100.1");

        Assert.NotNull(result);
        Assert.Contains("different candidate record", result);
    }

    [Fact]
    public async Task EvaluateHeuristics_DoesNotFlagPhoneReuse_ForTheCandidatesOwnRecord()
    {
        var service = BuildService();
        var candidateId = CreateCandidate(phone: "555-0100");

        var result = await service.EvaluateHeuristics(candidateId, Guid.NewGuid(), email: null, phone: "555-0100", ipAddress: "198.51.100.1");

        Assert.Null(result);
    }

    [Fact]
    public async Task EvaluateHeuristics_ShortCircuits_ReturningOnlyTheIpVelocityMessage_WhenBothIpAndDomainCross()
    {
        var service = BuildService(new Dictionary<string, string?>
        {
            ["ApplicationIntegrityIpVelocityThreshold"] = "2",
            ["ApplicationIntegrityEmailDomainVelocityThreshold"] = "2",
        });
        var auditService = GetService<AuditService>();
        userContext.IpAddress = "203.0.113.9";

        // Cross the IP threshold.
        await auditService.Log(AuditSubjectTypeConstants.Ticket, Guid.NewGuid(), AuditActionConstants.Create, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        await auditService.Log(AuditSubjectTypeConstants.Ticket, Guid.NewGuid(), AuditActionConstants.Create, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        // ALSO cross the email-domain threshold for the same submission's domain.
        var jobId = CreateJob();
        for (var i = 0; i < 2; i++)
        {
            var existingCandidateId = CreateCandidate(email: $"person{i}@bothcross.com");
            CreateTicket(existingCandidateId, jobId);
        }

        var candidateId = CreateCandidate(email: "person-new@bothcross.com");
        var result = await service.EvaluateHeuristics(candidateId, jobId, "person-new@bothcross.com", phone: null, ipAddress: "203.0.113.9");

        Assert.NotNull(result);
        Assert.Contains("IP address", result);
        Assert.DoesNotContain("bothcross.com", result);
    }

    // ---- BlockedEmails ----

    [Fact]
    public async Task BlockedEmails_ReturnsTheEmailsIsBlocklistedWouldBlock_LowerCasedAndTrimmed_IgnoringIpEntriesAndBlanks()
    {
        var service = BuildService();
        await service.AddBlocklistEntry(new SaveSpamBlocklistEntryModel { Type = SpamBlocklistEntryTypeConstants.Email, Value = "blocked@evil.com" });
        await service.AddBlocklistEntry(new SaveSpamBlocklistEntryModel { Type = SpamBlocklistEntryTypeConstants.EmailDomain, Value = "spam.org" });
        using (var context = OpenTenantContext())
        {
            context.SpamBlocklistEntry.Add(new TenantEntity.SpamBlocklistEntry { Type = SpamBlocklistEntryTypeConstants.IpAddress, Value = "ipish@good.com" });
            context.SaveChanges();
        }

        var emails = new[] { "  Blocked@Evil.com ", "someone@SPAM.org", "clean@good.com", "ipish@good.com", "", "   ", "other@evil.com" };
        var blocked = await service.BlockedEmails(emails);

        Assert.Equal(new[] { "blocked@evil.com", "someone@spam.org" }.Order(StringComparer.Ordinal), blocked.Order(StringComparer.Ordinal));
        foreach (var email in emails.Where(x => !string.IsNullOrWhiteSpace(x)))
            Assert.Equal(await service.IsBlocklisted(email, ipAddress: null), blocked.Contains(email.Trim().ToLowerInvariant()));
    }

    [Fact]
    public async Task BlockedEmails_EmptyInput_ReturnsAnEmptySet()
    {
        var service = BuildService();
        await service.AddBlocklistEntry(new SaveSpamBlocklistEntryModel { Type = SpamBlocklistEntryTypeConstants.Email, Value = "blocked@evil.com" });

        Assert.Empty(await service.BlockedEmails([]));
        Assert.Empty(await service.BlockedEmails(["", " "]));
    }

    // ---- EvaluateHeuristicsBatch ----

    [Fact]
    public async Task EvaluateHeuristicsBatch_EmptyInput_ReturnsAnEmptyDictionary()
        => Assert.Empty(await BuildService().EvaluateHeuristicsBatch([]));

    [Fact]
    public async Task EvaluateHeuristicsBatch_EqualsSequentialEvaluateHeuristicsCalls_ForAMixedBatch()
    {
        // Domain threshold 5 (one earlier ticket of x.com is already in the database), cross-job threshold 3 (default).
        var service = BuildService(new Dictionary<string, string?> { ["ApplicationIntegrityEmailDomainVelocityThreshold"] = "5" });
        var jobs = Enumerable.Range(0, 4).Select(_ => CreateJob()).ToList();

        // Existing data: a candidate with a ticket on the x.com domain, and one that owns a phone number.
        CreateTicket(CreateCandidate(email: "existing@x.com"), jobs[0]);
        CreateCandidate(phone: "555-0100");

        // The batch's candidates exist before the push but carry no phone yet (the sequential run sets it item by item).
        var a = CreateCandidate(email: "a@x.com");
        var b = CreateCandidate(email: "b@x.com");
        var e = CreateCandidate(email: "e@y.com");
        var f = CreateCandidate(email: "f@y.com");
        var g = CreateCandidate(email: "g@z.com");
        var h = CreateCandidate();

        var items = new List<ApplicationHeuristicInput>
        {
            new(Guid.NewGuid(), a, jobs[0], "a@x.com", null),
            new(Guid.NewGuid(), a, jobs[1], "A@x.com", null),
            new(Guid.NewGuid(), a, jobs[2], "a@x.com", null),        // third distinct job is only reached by the next one
            new(Guid.NewGuid(), a, jobs[3], "a@x.com", null),        // cross-job: 3 earlier distinct jobs
            new(Guid.NewGuid(), b, jobs[0], "b@x.com", null),        // domain: 1 existing + 4 earlier
            new(Guid.NewGuid(), e, jobs[0], "e@y.com", "555-0100"),  // phone of an existing candidate
            new(Guid.NewGuid(), f, jobs[0], "f@y.com", "555-0200"),
            new(Guid.NewGuid(), g, jobs[0], "g@z.com", "555-0200"),  // phone shared with an earlier candidate of the batch
            new(Guid.NewGuid(), h, jobs[0], null, null),
            new(Guid.NewGuid(), f, jobs[1], "f@y.com", "555-0200"),  // flagged by g's phone
        };

        var batch = await service.EvaluateHeuristicsBatch(items);

        // Sequential reference: each item evaluated, then committed (candidate phone, ticket), before the next.
        var sequential = new Dictionary<Guid, string?>();
        foreach (var item in items)
        {
            if (!string.IsNullOrWhiteSpace(item.Phone))
            {
                using var context = OpenTenantContext();
                context.Candidate.Single(x => x.Id == item.CandidateId).Phone = item.Phone;
                context.SaveChanges();
            }

            sequential[item.Key] = await service.EvaluateHeuristics(item.CandidateId, item.JobId, item.Email, item.Phone, ipAddress: null);
            CreateTicket(item.CandidateId, item.JobId);
        }

        Assert.Equal(items.Count, batch.Count);
        foreach (var item in items)
            Assert.Equal(sequential[item.Key], batch[item.Key]);

        // Guard against a vacuous comparison: the interesting rules really fired.
        Assert.Null(batch[items[0].Key]);
        Assert.Contains("distinct jobs", batch[items[3].Key]);
        Assert.Contains("x.com email domain", batch[items[4].Key]);
        Assert.Contains("different candidate record", batch[items[5].Key]);
        Assert.Null(batch[items[6].Key]);
        Assert.Contains("different candidate record", batch[items[7].Key]);
        Assert.Null(batch[items[8].Key]);
        Assert.Contains("different candidate record", batch[items[9].Key]);
    }
}
