using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Services;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Application.Services;

/// <summary>TIER0-CHUNK7-SPEC.md §0 Decisions 4/5/6, §7: the one genuinely complex method this
/// chunk adds. Covers GetQuestions' visibility gate, required-question enforcement, candidate
/// de-duplication by email (every combination), the one-live-ticket-per-(Candidate,Job) rule, a
/// job that becomes invisible between load and submit, the system-created TicketStageTransition's
/// ActorUserId==null/IsAutomated==true, and RecordFunnelEvents' batch cap/shape.</summary>
public class AnonymousApplicationServiceTests : TestBase
{
    /// <summary>TIER0-CHUNK22-SPEC.md §8 — Submit's constructor grew two dependencies this
    /// chunk: a real ApplicationIntegrityService (config overrides let a test lower a threshold
    /// to something small rather than hitting a real default, the same
    /// ConfigurationBuilder().AddInMemoryCollection(...) pattern ApplicationIntegrityServiceTests
    /// already established) and a real NoopIdentityVerificationService (it cannot fail in a way
    /// worth faking, per its own doc comment).</summary>
    /// <summary>The Career-Site-Source fix's constructor addition — ICandidateService — is
    /// resolved the same way every other CandidateService.BuildService() in this Tests project
    /// builds one (see e.g. CandidateServiceAuditTests), not through any DI container:
    /// GetService&lt;T&gt; (TestBase) is plain positional Activator.CreateInstance, prepending
    /// serviceConfiguration and then using ctorArgs in order for the rest of the target
    /// constructor's parameters. So this just adds the CandidateService as an explicit 4th
    /// ctorArg, matching AnonymousApplicationService's new 5th constructor parameter
    /// position.</summary>
    private CandidateService GetCandidateServiceForApplication()
        => GetService<CandidateService>(
            GetService<AuditService>(),
            new FakeResumeStorageService(),
            new FakeResumeParsingService(null),
            GetJobAuthorizationService(),
            GetAutomationTriggerService());

    private AnonymousApplicationService GetAnonymousApplicationService(Dictionary<string, string?>? integrityConfigOverrides = null)
        => GetService<AnonymousApplicationService>(
            GetService<AuditService>(),
            GetService<ApplicationIntegrityService>(new ConfigurationBuilder().AddInMemoryCollection(integrityConfigOverrides ?? []).Build()),
            new NoopIdentityVerificationService(NullLogger<NoopIdentityVerificationService>.Instance),
            GetCandidateServiceForApplication());

    private void SeedBlocklistEntry(SpamBlocklistEntryTypeConstants type, string value)
    {
        using var context = OpenTenantContext();
        context.SpamBlocklistEntry.Add(new TenantEntity.SpamBlocklistEntry { Type = type, Value = value, AddedByUserId = Guid.NewGuid() });
        context.SaveChanges();
    }

    private void CreateCompany(bool identityVerificationEnabled)
    {
        using var context = OpenTenantContext();
        context.Company.Add(new TenantEntity.Company { Name = "Acme", IdentityVerificationEnabled = identityVerificationEnabled });
        context.SaveChanges();
    }

    private TenantEntity.Job CreateJob(bool isPosted = true, bool isOpen = true, bool isConfidential = false)
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var job = new TenantEntity.Job
        {
            Title = "Engineer",
            PipelineId = pipelineId,
            IsPosted = isPosted,
            IsOpen = isOpen,
            IsConfidential = isConfidential,
            PostedAt = isPosted ? DateTime.UtcNow : null,
        };
        context.Job.Add(job);
        context.SaveChanges();
        return job;
    }

    private TenantEntity.CustomField CreateCustomField(bool isRequired)
    {
        using var context = OpenTenantContext();
        var field = new TenantEntity.CustomField
        {
            Name = $"Field-{Guid.NewGuid():N}",
            Type = CustomFieldTypeConstants.Text,
            IsRequired = isRequired,
        };
        context.CustomField.Add(field);
        context.SaveChanges();
        return field;
    }

    private TenantEntity.JobCustomField AddQuestion(Guid jobId, Guid customFieldId, int displayOrder, bool? overrideRequired = null)
    {
        using var context = OpenTenantContext();
        var jcf = new TenantEntity.JobCustomField
        {
            JobId = jobId,
            CustomFieldId = customFieldId,
            DisplayOrder = displayOrder,
            IsRequiredOverride = overrideRequired,
        };
        context.JobCustomField.Add(jcf);
        context.SaveChanges();
        return jcf;
    }

    private static SubmitApplicationModel BasicModel(string? email = "candidate@example.com") => new()
    {
        FirstName = "Ada",
        LastName = "Lovelace",
        Email = email,
    };

    [Fact]
    public async Task GetQuestions_ReturnsOrderedQuestions_ForAVisibleJob()
    {
        var job = CreateJob();
        var f1 = CreateCustomField(false);
        var f2 = CreateCustomField(true);
        AddQuestion(job.Id, f2.Id, 0);
        AddQuestion(job.Id, f1.Id, 1);

        var service = GetAnonymousApplicationService();
        var questions = (await service.GetQuestions(job.Id)).Items;

        Assert.Equal([f2.Id, f1.Id], questions.Select(x => x.CustomFieldId));
        Assert.True(questions[0].IsRequired);
        Assert.False(questions[1].IsRequired);
    }

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public async Task GetQuestions_ThrowsNotFound_ForAnInvisibleJob(bool isPosted, bool isOpen, bool isConfidential)
    {
        var job = CreateJob(isPosted, isOpen, isConfidential);
        var service = GetAnonymousApplicationService();

        await Assert.ThrowsAnyAsync<Exception>(() => service.GetQuestions(job.Id));
    }

    [Fact]
    public async Task Submit_CreatesANewCandidateAndTicket_WhenEmailIsNew()
    {
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        var ticket = await service.Submit(job.Id, BasicModel("new@example.com"));

        Assert.Equal(job.Id, ticket.JobId);
        using var context = OpenTenantContext();
        var candidate = context.Candidate.Single(x => x.Id == ticket.CandidateId);
        Assert.Equal("new@example.com", candidate.Email);
        Assert.Equal("Ada", candidate.FirstName);
    }

    [Fact]
    public async Task Submit_RecordsTheCareerSiteAsTheTicketSource_AndNoIntegrationClient()
    {
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        var ticket = await service.Submit(job.Id, BasicModel("source@example.com"));

        using var context = OpenTenantContext();
        var row = context.Ticket.Single(x => x.Id == ticket.Id);
        Assert.Equal("Career Site", row.Source);
        Assert.Null(row.IntegrationClientId);
        Assert.Null(row.ExternalSubmission);
    }

    [Fact]
    public async Task Submit_ReusesTheExistingCandidate_WhenEmailMatchesCaseInsensitively_AndHasNoLiveTicket()
    {
        var job = CreateJob();
        Guid existingCandidateId;
        using (var context = OpenTenantContext())
        {
            var candidate = new TenantEntity.Candidate { FirstName = "Old", LastName = "Name", Email = "Match@Example.com" };
            context.Candidate.Add(candidate);
            context.SaveChanges();
            existingCandidateId = candidate.Id;
        }

        var service = GetAnonymousApplicationService();
        var ticket = await service.Submit(job.Id, BasicModel("match@example.com"));

        Assert.Equal(existingCandidateId, ticket.CandidateId);
        using (var context = OpenTenantContext())
        {
            Assert.Single(context.Candidate); // no duplicate Candidate created
        }
    }

    [Fact]
    public async Task Submit_Rejects_ASecondApplicationToTheSameJob_WhileTheFirstTicketIsLive()
    {
        // TIER0-CHUNK22-SPEC.md §0 Decision 3/11's regression test: this rule previously threw a
        // bare InvalidOperationException, which — with no exception-handling middleware anywhere
        // in this solution (confirmed by Chunk 22 Session 0) — surfaced as an unhandled 500, not
        // the 409 the docs described. Same rule, same condition, now a typed exception
        // PublicApplicationController.Apply maps to a real 409.
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        await service.Submit(job.Id, BasicModel("dup@example.com"));

        await Assert.ThrowsAsync<DuplicateApplicationException>(
            () => service.Submit(job.Id, BasicModel("dup@example.com")));

        using var context = OpenTenantContext();
        var entry = context.AuditEntry.Single(x => x.SubjectType == AuditSubjectTypeConstants.ApplicationIntegrityBlock);
        Assert.Equal(AuditResultConstants.Denied, entry.Result);
        Assert.Equal(Guid.Empty, entry.SubjectId);
    }

    [Fact]
    public async Task Submit_ThrowsApplicationBlockedException_WhenEmailMatchesABlocklistEntry()
    {
        SeedBlocklistEntry(SpamBlocklistEntryTypeConstants.Email, "blocked@example.com");
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        await Assert.ThrowsAsync<ApplicationBlockedException>(
            () => service.Submit(job.Id, BasicModel("blocked@example.com")));

        using var context = OpenTenantContext();
        Assert.Empty(context.Candidate);
        Assert.Empty(context.Ticket);
        var entry = context.AuditEntry.Single(x => x.SubjectType == AuditSubjectTypeConstants.ApplicationIntegrityBlock);
        Assert.Equal(AuditResultConstants.Denied, entry.Result);
        Assert.Equal(Guid.Empty, entry.SubjectId);
    }

    [Fact]
    public async Task Submit_ThrowsApplicationBlockedException_WhenEmailDomainMatchesABlocklistEntry()
    {
        SeedBlocklistEntry(SpamBlocklistEntryTypeConstants.EmailDomain, "spamdomain.com");
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        await Assert.ThrowsAsync<ApplicationBlockedException>(
            () => service.Submit(job.Id, BasicModel("someone@spamdomain.com")));

        using var context = OpenTenantContext();
        Assert.Empty(context.Candidate);
        Assert.Empty(context.Ticket);
    }

    [Fact]
    public async Task Submit_ThrowsApplicationBlockedException_WhenIpAddressMatchesABlocklistEntry()
    {
        SeedBlocklistEntry(SpamBlocklistEntryTypeConstants.IpAddress, "198.51.100.99");
        userContext.IpAddress = "198.51.100.99";
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        await Assert.ThrowsAsync<ApplicationBlockedException>(
            () => service.Submit(job.Id, BasicModel("unrelated@example.com")));

        using var context = OpenTenantContext();
        Assert.Empty(context.Candidate);
        Assert.Empty(context.Ticket);
    }

    [Fact]
    public async Task Submit_FlagsIntegrity_WhenAHeuristicThresholdIsCrossed_ButStillSucceeds()
    {
        // IP velocity (Decision 4 Tier 2/Decision 5) — never blocks, only flags. Threshold
        // lowered to 2 so the third submission from the same IP is the one that crosses it
        // (EvaluateHeuristics runs before its own submission's own AuditEntry is written, so it
        // only ever sees the PRIOR submissions' rows).
        var job = CreateJob();
        var service = GetAnonymousApplicationService(new Dictionary<string, string?> { ["ApplicationIntegrityIpVelocityThreshold"] = "2" });
        userContext.IpAddress = "203.0.113.50";

        await service.Submit(job.Id, BasicModel("first@example.com"));
        await service.Submit(job.Id, BasicModel("second@example.com"));
        var thirdTicket = await service.Submit(job.Id, BasicModel("third@example.com"));

        Assert.True(thirdTicket.IntegrityFlagged);
        Assert.Contains("IP address", thirdTicket.IntegrityFlagReason);

        using var context = OpenTenantContext();
        var saved = context.Ticket.Single(x => x.Id == thirdTicket.Id);
        Assert.True(saved.IntegrityFlagged);
        Assert.Equal(thirdTicket.IntegrityFlagReason, saved.IntegrityFlagReason);
    }

    [Fact]
    public async Task Submit_OptOutOfIntegrityChecks_SuppressesTheHeuristicFlag()
    {
        var job = CreateJob();
        var service = GetAnonymousApplicationService(new Dictionary<string, string?> { ["ApplicationIntegrityIpVelocityThreshold"] = "2" });
        userContext.IpAddress = "203.0.113.51";

        await service.Submit(job.Id, BasicModel("optout-first@example.com"));
        await service.Submit(job.Id, BasicModel("optout-second@example.com"));

        var model = BasicModel("optout-third@example.com");
        model.OptOutOfIntegrityChecks = true;
        var thirdTicket = await service.Submit(job.Id, model);

        Assert.False(thirdTicket.IntegrityFlagged);
        Assert.Null(thirdTicket.IntegrityFlagReason);
    }

    [Fact]
    public async Task Submit_OptOutOfIntegrityChecks_DoesNotSuppressTheBlocklistHardBlock()
    {
        // TIER0-CHUNK22-SPEC.md §0 Decision 14 — the opt-out only ever suppresses Tier-2
        // heuristics, never the admin blocklist.
        SeedBlocklistEntry(SpamBlocklistEntryTypeConstants.Email, "blocked-optout@example.com");
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        var model = BasicModel("blocked-optout@example.com");
        model.OptOutOfIntegrityChecks = true;

        await Assert.ThrowsAsync<ApplicationBlockedException>(() => service.Submit(job.Id, model));
    }

    [Fact]
    public async Task Submit_OptOutOfIntegrityChecks_DoesNotSuppressTheTier1DuplicateRule()
    {
        // TIER0-CHUNK22-SPEC.md §0 Decision 14 — the opt-out only ever suppresses Tier-2
        // heuristics, never the Tier-1 same-candidate/same-job/live-ticket rule.
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        await service.Submit(job.Id, BasicModel("dup-optout@example.com"));

        var model = BasicModel("dup-optout@example.com");
        model.OptOutOfIntegrityChecks = true;

        await Assert.ThrowsAsync<DuplicateApplicationException>(() => service.Submit(job.Id, model));
    }

    [Fact]
    public async Task Submit_SetsIdentityVerificationStatusToNotSupported_ForANewCandidate_WhenCompanyIdentityVerificationEnabledIsTrue()
    {
        CreateCompany(identityVerificationEnabled: true);
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        var ticket = await service.Submit(job.Id, BasicModel("verify@example.com"));

        using var context = OpenTenantContext();
        var candidate = context.Candidate.Single(x => x.Id == ticket.CandidateId);
        Assert.Equal(IdentityVerificationStatusConstants.NotSupported, candidate.IdentityVerificationStatus);
    }

    [Fact]
    public async Task Submit_LeavesIdentityVerificationStatusNull_WhenCompanyIdentityVerificationEnabledIsFalse()
    {
        // No Company row at all is also the common/default case (TestBase seeds none) — Submit
        // must not throw when Company doesn't exist yet, and must leave the new Candidate's
        // status null (the "never requested" default, Decision 17).
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        var ticket = await service.Submit(job.Id, BasicModel("noverify@example.com"));

        using var context = OpenTenantContext();
        var candidate = context.Candidate.Single(x => x.Id == ticket.CandidateId);
        Assert.Null(candidate.IdentityVerificationStatus);
    }

    [Fact]
    public async Task Submit_DoesNotReVerify_AReturningCandidatesSecondApplication()
    {
        CreateCompany(identityVerificationEnabled: true);
        var jobOne = CreateJob();
        var jobTwo = CreateJob();
        var service = GetAnonymousApplicationService();

        var firstTicket = await service.Submit(jobOne.Id, BasicModel("returning@example.com"));

        // Simulate a hypothetical real vendor having since verified this candidate — if Submit's
        // second application were to mistakenly re-request verification,
        // NoopIdentityVerificationService would overwrite this back to NotSupported
        // (Decision 17: "not re-evaluated on a returning candidate's later application").
        using (var context = OpenTenantContext())
        {
            var candidate = context.Candidate.Single(x => x.Id == firstTicket.CandidateId);
            candidate.IdentityVerificationStatus = IdentityVerificationStatusConstants.Verified;
            context.SaveChanges();
        }

        await service.Submit(jobTwo.Id, BasicModel("returning@example.com"));

        using (var context = OpenTenantContext())
        {
            var candidate = context.Candidate.Single(x => x.Id == firstTicket.CandidateId);
            Assert.Equal(IdentityVerificationStatusConstants.Verified, candidate.IdentityVerificationStatus);
        }
    }

    [Fact]
    public async Task Submit_Allows_ASecondApplicationToTheSameJob_OnceTheFirstTicketIsTerminal()
    {
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        var firstTicket = await service.Submit(job.Id, BasicModel("reapply@example.com"));

        // Move the first ticket to a terminal (Rejected-kind) stage directly, simulating staff
        // action, without going through TicketService (out of scope for this test).
        using (var context = OpenTenantContext())
        {
            var rejectedStage = context.PipelineStage.Single(x => x.PipelineId == job.PipelineId && x.Kind == StageKindConstants.Rejected);
            var ticket = context.Ticket.Single(x => x.Id == firstTicket.Id);
            ticket.CurrentStageId = rejectedStage.Id;
            context.SaveChanges();
        }

        var secondTicket = await service.Submit(job.Id, BasicModel("reapply@example.com"));

        Assert.NotEqual(firstTicket.Id, secondTicket.Id);
        Assert.Equal(firstTicket.CandidateId, secondTicket.CandidateId);
    }

    [Fact]
    public async Task Submit_SetsSourceToCareerSite_ForANewCandidate()
    {
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        var ticket = await service.Submit(job.Id, BasicModel("career-site@example.com"));

        using var context = OpenTenantContext();
        var candidate = context.Candidate.Single(x => x.Id == ticket.CandidateId);
        Assert.Equal("Career Site", candidate.Source);

        var history = context.CandidateSourceHistory.Single(x => x.CandidateId == candidate.Id);
        Assert.Equal("Career Site", history.Source);
        Assert.Null(history.ValidTo);
    }

    [Theory]
    [InlineData("flyer")]
    [InlineData("FLYER")]
    [InlineData(" Flyer ")]
    public async Task Submit_RecordsFlyerQrAsTheSource_ForANewCandidate_WhenSourceIsFlyer(string requested)
    {
        var job = CreateJob();
        var service = GetAnonymousApplicationService();
        var model = BasicModel("flyer@example.com");
        model.Source = requested;

        var ticket = await service.Submit(job.Id, model);

        using var context = OpenTenantContext();
        Assert.Equal("Flyer / QR", context.Ticket.Single(x => x.Id == ticket.Id).Source);
        var candidate = context.Candidate.Single(x => x.Id == ticket.CandidateId);
        Assert.Equal("Flyer / QR", candidate.Source);
        Assert.Equal("Flyer / QR", context.CandidateSourceHistory.Single(x => x.CandidateId == candidate.Id).Source);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("linkedin")]
    [InlineData("Career Site")]
    [InlineData("<script>alert(1)</script>")]
    public async Task Submit_IgnoresAnyUnknownSource_AndRecordsCareerSite(string? requested)
    {
        var job = CreateJob();
        var service = GetAnonymousApplicationService();
        var model = BasicModel("unknown-source@example.com");
        model.Source = requested;

        var ticket = await service.Submit(job.Id, model);

        using var context = OpenTenantContext();
        Assert.Equal("Career Site", context.Ticket.Single(x => x.Id == ticket.Id).Source);
        Assert.Equal("Career Site", context.Candidate.Single(x => x.Id == ticket.CandidateId).Source);
    }

    [Fact]
    public async Task Submit_KeepsTheExistingCandidatesSource_WhenTheyReapplyThroughAFlyer()
    {
        var jobOne = CreateJob();
        var jobTwo = CreateJob();
        var service = GetAnonymousApplicationService();
        var first = await service.Submit(jobOne.Id, BasicModel("flyer-reapply@example.com"));

        var model = BasicModel("flyer-reapply@example.com");
        model.Source = "flyer";
        var second = await service.Submit(jobTwo.Id, model);

        using var context = OpenTenantContext();
        Assert.Equal("Career Site", context.Candidate.Single(x => x.Id == first.CandidateId).Source);
        Assert.Equal("Career Site", context.Ticket.Single(x => x.Id == first.Id).Source);
        Assert.Equal("Flyer / QR", context.Ticket.Single(x => x.Id == second.Id).Source);
    }

    [Fact]
    public async Task Submit_DoesNotChangeSource_ForAnExistingCandidateReapplying()
    {
        var jobTwo = CreateJob();
        Guid existingCandidateId;
        using (var context = OpenTenantContext())
        {
            var candidate = new TenantEntity.Candidate { FirstName = "Old", LastName = "Name", Email = "referral-reapply@example.com", Source = "Referral" };
            context.Candidate.Add(candidate);
            context.SaveChanges();
            existingCandidateId = candidate.Id;
            context.CandidateSourceHistory.Add(new TenantEntity.CandidateSourceHistory
            {
                CandidateId = existingCandidateId,
                Source = "Referral",
                ValidFrom = DateTime.UtcNow.AddDays(-30),
                ValidTo = null,
            });
            context.SaveChanges();
        }

        var service = GetAnonymousApplicationService();

        // A different job — the existing candidate has no live ticket for jobTwo, so this isn't
        // blocked by the one-live-ticket-per-(Candidate,Job) rule.
        await service.Submit(jobTwo.Id, BasicModel("referral-reapply@example.com"));

        using (var context = OpenTenantContext())
        {
            var candidate = context.Candidate.Single(x => x.Id == existingCandidateId);
            Assert.Equal("Referral", candidate.Source);

            Assert.DoesNotContain(context.CandidateSourceHistory.Where(x => x.CandidateId == existingCandidateId),
                x => x.Source == "Career Site");
        }
    }

    [Fact]
    public async Task Submit_AlwaysCreatesANewCandidate_WhenEmailIsNull()
    {
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        await service.Submit(job.Id, BasicModel(null));
        await service.Submit(job.Id, BasicModel(null));

        using var context = OpenTenantContext();
        Assert.Equal(2, context.Candidate.Count());
    }

    [Fact]
    public async Task Submit_Rejects_AMissingRequiredAnswer()
    {
        var job = CreateJob();
        var required = CreateCustomField(true);
        AddQuestion(job.Id, required.Id, 0);
        var service = GetAnonymousApplicationService();

        var model = BasicModel();
        // No entry in model.Answers for the required question.

        await Assert.ThrowsAsync<ArgumentException>(() => service.Submit(job.Id, model));
    }

    [Fact]
    public async Task Submit_Succeeds_WhenAnOptionalQuestionIsUnanswered()
    {
        var job = CreateJob();
        var optional = CreateCustomField(false);
        AddQuestion(job.Id, optional.Id, 0);
        var service = GetAnonymousApplicationService();

        var ticket = await service.Submit(job.Id, BasicModel());

        Assert.NotEqual(Guid.Empty, ticket.Id);
    }

    [Fact]
    public async Task Submit_Succeeds_WhenARequiredQuestionIsAnswered()
    {
        var job = CreateJob();
        var required = CreateCustomField(true);
        var jcf = AddQuestion(job.Id, required.Id, 0);
        var service = GetAnonymousApplicationService();

        var model = BasicModel();
        model.Answers[required.Id] = "yes";

        var ticket = await service.Submit(job.Id, model);

        using var context = OpenTenantContext();
        var savedTicket = context.Ticket.Single(x => x.Id == ticket.Id);
        Assert.Equal("yes", savedTicket.CustomFieldValues[required.Id]);
        Assert.NotEqual(Guid.Empty, jcf.Id);
    }

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public async Task Submit_Rejects_AJobThatBecameInvisibleSinceItWasLoaded(bool isPosted, bool isOpen, bool isConfidential)
    {
        var job = CreateJob(isPosted, isOpen, isConfidential);
        var service = GetAnonymousApplicationService();

        await Assert.ThrowsAnyAsync<Exception>(() => service.Submit(job.Id, BasicModel()));
    }

    [Fact]
    public async Task Submit_WritesTheInitialTransition_WithNullActorAndIsAutomatedTrue()
    {
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        var ticket = await service.Submit(job.Id, BasicModel());

        using var context = OpenTenantContext();
        var transition = context.TicketStageTransition.Single(x => x.TicketId == ticket.Id);

        Assert.Null(transition.ActorUserId);
        Assert.True(transition.IsAutomated);
        Assert.Null(transition.FromStageId);
        Assert.False(transition.WasSkipped);
    }

    [Fact]
    public async Task Submit_PlacesTheTicket_OnThePipelinesFirstStage()
    {
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        var ticket = await service.Submit(job.Id, BasicModel());

        using var context = OpenTenantContext();
        var firstStage = context.PipelineStage.Where(x => x.PipelineId == job.PipelineId).OrderBy(x => x.Ordinal).First();
        Assert.Equal(firstStage.Id, ticket.CurrentStageId);
    }

    [Fact]
    public async Task Submit_StoresResumeStorageKeyAndFileName_OnTheCandidate()
    {
        var job = CreateJob();
        var service = GetAnonymousApplicationService();

        var model = BasicModel("resume@example.com");
        model.ResumeStorageKey = "abc123";
        model.ResumeFileName = "resume.pdf";

        var ticket = await service.Submit(job.Id, model);

        using var context = OpenTenantContext();
        var candidate = context.Candidate.Single(x => x.Id == ticket.CandidateId);
        Assert.Equal("abc123", candidate.ResumeUrl);
        Assert.Equal("resume.pdf", candidate.ResumeFileName);
    }

    [Fact]
    public async Task RecordFunnelEvents_WritesOneRowPerEvent()
    {
        var job = CreateJob();
        var service = GetAnonymousApplicationService();
        var sessionId = Guid.NewGuid();

        await service.RecordFunnelEvents(job.Id, new RecordFunnelEventsAnonymousApplicationModel
        {
            Events = [
                new FunnelEventModel { SessionId = sessionId, EventType = ApplicationFunnelEventTypeConstants.Started },
                new FunnelEventModel { SessionId = sessionId, EventType = ApplicationFunnelEventTypeConstants.Submitted },
            ],
        });

        using var context = OpenTenantContext();
        var events = context.ApplicationFunnelEvent.Where(x => x.SessionId == sessionId).ToList();
        Assert.Equal(2, events.Count);
        Assert.All(events, x => Assert.Equal(job.Id, x.JobId));
    }

    [Fact]
    public async Task RecordFunnelEvents_Rejects_ABatchLargerThanTheCap()
    {
        var job = CreateJob();
        var service = GetAnonymousApplicationService();
        var sessionId = Guid.NewGuid();

        var events = Enumerable.Range(0, AnonymousApplicationService.MaxFunnelEventBatchSize + 1)
            .Select(_ => new FunnelEventModel { SessionId = sessionId, EventType = ApplicationFunnelEventTypeConstants.QuestionViewed })
            .ToList();

        await Assert.ThrowsAsync<ArgumentException>(() => service.RecordFunnelEvents(job.Id, new RecordFunnelEventsAnonymousApplicationModel { Events = events }));
    }

    [Fact]
    public async Task RecordFunnelEvents_Allows_ABatchAtExactlyTheCap()
    {
        var job = CreateJob();
        var service = GetAnonymousApplicationService();
        var sessionId = Guid.NewGuid();

        var events = Enumerable.Range(0, AnonymousApplicationService.MaxFunnelEventBatchSize)
            .Select(_ => new FunnelEventModel { SessionId = sessionId, EventType = ApplicationFunnelEventTypeConstants.QuestionViewed })
            .ToList();

        await service.RecordFunnelEvents(job.Id, new RecordFunnelEventsAnonymousApplicationModel { Events = events });

        using var context = OpenTenantContext();
        Assert.Equal(AnonymousApplicationService.MaxFunnelEventBatchSize, context.ApplicationFunnelEvent.Count(x => x.SessionId == sessionId));
    }
}
