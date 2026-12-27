using Microsoft.Extensions.Configuration;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Integration.Services;

/// <summary>Chunk 46e: /applications (INTEGRATION-API-SPEC.md 6.5) with two clients: the rules in order, create-once and replay,
/// the feed, withdraw, screener answers, the blocklist, and client isolation. The real ticket service (and the real automation
/// trigger service inside it) is used, so "no automation fires" is proven against the real guard.</summary>
public class IntegrationApplicationServiceTests : IntegrationServiceTestBase
{
    private const string OwnJob = "4821";

    private static UpsertIntegrationApplicationModel Apply(
        string candidate = "c-1", string? job = OwnJob, Guid? posting = null, string? coverLetter = null, string? source = null,
        DateTime? appliedAt = null, Dictionary<Guid, string?>? answers = null, List<IntegrationSupplementalAnswerModel>? supplemental = null)
        => new()
        {
            CandidateExternalId = candidate,
            JobExternalId = posting.HasValue ? null : job,
            PostingId = posting,
            CoverLetter = coverLetter,
            Source = source,
            AppliedAt = appliedAt,
            Answers = answers ?? [],
            SupplementalAnswers = supplemental ?? [],
        };

    private static UpsertIntegrationCandidateModel Person(string email = "dana@example.com", string first = "Dana", string last = "Reyes")
        => new() { FirstName = first, LastName = last, Email = email, Phone = "+15125550100" };

    /// <summary>Client <paramref name="clientId"/> owns job <see cref="OwnJob"/> (open) and has sent candidate "c-1".</summary>
    private async Task<Guid> Arrange(Guid clientId, string candidate = "c-1", string email = "dana@example.com", string jobExternalId = OwnJob,
        IntegrationJobStatusConstants status = IntegrationJobStatusConstants.Open)
    {
        var job = await Jobs(clientId).Upsert(jobExternalId, Push(status: status));
        await Candidates(clientId).Upsert(candidate, Person(email));
        return job.Id;
    }

    private TenantEntity.Ticket TicketRow(Guid id)
    {
        using var context = OpenTenantContext();
        return context.Ticket.AsNoTracking().Single(x => x.Id == id);
    }

    private int TicketCount()
    {
        using var context = OpenTenantContext();
        return context.Ticket.Count();
    }

    private Guid StageOf(string name, Guid? pipelineId = null)
    {
        using var context = OpenTenantContext();
        var pipeline = pipelineId ?? context.Pipeline.Single(x => x.IsDefault).Id;
        return context.PipelineStage.Single(x => x.PipelineId == pipeline && x.Name == name).Id;
    }

    private Guid AddStage(string name, StageKindConstants kind, StageMilestoneConstants milestone, int ordinal, string? candidateFacingName = null)
    {
        using var context = OpenTenantContext();
        var stage = new TenantEntity.PipelineStage
        {
            PipelineId = context.Pipeline.Single(x => x.IsDefault).Id,
            Name = name,
            CandidateFacingName = candidateFacingName,
            Ordinal = ordinal,
            Kind = kind,
            Milestone = milestone,
        };
        context.PipelineStage.Add(stage);
        context.SaveChanges();
        return stage.Id;
    }

    private Guid AddOutcomeReason(string name, StageKindConstants kind)
    {
        using var context = OpenTenantContext();
        var reason = new TenantEntity.OutcomeReason { Name = name, StageKind = kind };
        context.OutcomeReason.Add(reason);
        context.SaveChanges();
        return reason.Id;
    }

    private async Task Move(Guid ticketId, Guid stageId, Guid? outcomeReasonId = null)
        => await GetTicketService().MoveStage(ticketId, new MoveTicketStageModel { StageId = stageId, OutcomeReasonId = outcomeReasonId });

    // ---------- create (rules 1, 6, 8) ----------

    [Fact]
    public async Task Upsert_OwnJob_CreatesTheTicketOnTheFirstStage_WithClientSourceSubmissionAndFirstTransition()
    {
        var jobId = await Arrange(ClientA);
        var appliedAt = new DateTime(2026, 9, 29, 13, 58, 0, DateTimeKind.Utc);

        var result = await Applications(ClientA).Upsert("a-5531", Apply(
            coverLetter: "  I love ortho.  ", source: "Indeed", appliedAt: appliedAt,
            supplemental: [new IntegrationSupplementalAnswerModel { Question = " Compact licence? ", Answer = " Yes " }]));

        Assert.True(result.Created);
        Assert.Equal("a-5531", result.ExternalId);
        Assert.Equal("c-1", result.CandidateExternalId);
        Assert.Equal(OwnJob, result.JobExternalId);
        Assert.Null(result.PostingId);
        Assert.Equal(IntegrationApplicationStatusConstants.InReview, result.Status);
        Assert.Equal(StageKindConstants.Active, result.StageKind);
        Assert.Equal(StageMilestoneConstants.Applied, result.Milestone);
        Assert.Equal(appliedAt, result.AppliedAt);
        Assert.StartsWith($"{SiteBaseUrl}/careers/{TenantSlug}/portal/", result.PortalUrl);
        Assert.Empty(result.PendingActions);
        Assert.Null(result.OutcomeReason);

        var ticket = TicketRow(result.Id);
        Assert.Equal(ClientA, ticket.IntegrationClientId);
        Assert.Equal("Board A / Indeed", ticket.Source);
        Assert.Equal(jobId, ticket.JobId);
        Assert.False(string.IsNullOrEmpty(ticket.PortalToken));
        Assert.Equal("I love ortho.", ticket.ExternalSubmission!.CoverLetter);
        Assert.Equal(appliedAt, ticket.ExternalSubmission.SubmittedAt);
        var answer = Assert.Single(ticket.ExternalSubmission.SupplementalAnswers);
        Assert.Equal("Compact licence?", answer.Question);
        Assert.Equal("Yes", answer.Answer);

        using var context = OpenTenantContext();
        Assert.Equal(StageOf("New"), ticket.CurrentStageId);
        var transition = Assert.Single(context.TicketStageTransition.Where(x => x.TicketId == ticket.Id));
        Assert.Null(transition.FromStageId);
        Assert.Equal(ticket.CurrentStageId, transition.ToStageId);
        Assert.True(transition.IsAutomated);
        Assert.Null(transition.ActorUserId);
        var reference = context.ExternalReference.Single(x => x.EntityType == ExternalEntityTypeConstants.Application);
        Assert.Equal((ClientA, "a-5531", ticket.Id), (reference.IntegrationClientId, reference.ExternalId, reference.LocalId));
    }

    [Fact]
    public async Task Upsert_WithoutSubSource_UsesTheSourceLabelAlone_AndAppliedAtDefaultsToNow()
    {
        await Arrange(ClientA);
        var before = DateTime.UtcNow.AddSeconds(-1);

        var result = await Applications(ClientA).Upsert("a-1", Apply());

        Assert.Equal("Board A", TicketRow(result.Id).Source);
        Assert.InRange(result.AppliedAt, before, DateTime.UtcNow.AddSeconds(1));
    }

    [Fact]
    public async Task Upsert_InlineCandidate_UpsertsThePersonFirst_ThenApplies()
    {
        await Jobs(ClientA).Upsert(OwnJob, Push());

        var result = await Applications(ClientA).Upsert("a-1", new UpsertIntegrationApplicationModel
        {
            Candidate = new UpsertIntegrationApplicationCandidateModel { ExternalId = "c-77", FirstName = "Eli", LastName = "Park", Email = "eli@example.com" },
            JobExternalId = OwnJob,
        });

        Assert.True(result.Created);
        Assert.Equal("c-77", result.CandidateExternalId);
        Assert.Equal("Eli", (await Candidates(ClientA).Get("c-77")).FirstName);
        Assert.Equal("Board A", TicketRow(result.Id).Source);
    }

    [Fact]
    public async Task Upsert_UnknownCandidateExternalId_Is404CandidateNotFound()
    {
        await Jobs(ClientA).Upsert(OwnJob, Push());

        var ex = await Assert.ThrowsAsync<CodedNotFoundException>(() => Applications(ClientA).Upsert("a-1", Apply(candidate: "nobody")));

        Assert.Equal("candidate_not_found", ex.Code);
        Assert.Equal(0, TicketCount());
    }

    [Fact]
    public async Task Upsert_AnotherClientsCandidateId_Is404CandidateNotFound()
    {
        await Arrange(ClientA);
        await Jobs(ClientB).Upsert("b-job", Push());

        await Assert.ThrowsAsync<CodedNotFoundException>(() => Applications(ClientB).Upsert("a-1", Apply(candidate: "c-1", job: "b-job")));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("c-1", "inline")]
    public async Task Upsert_NeedsExactlyOneCandidateForm(string? reference, string? inline)
    {
        var model = new UpsertIntegrationApplicationModel
        {
            CandidateExternalId = reference,
            Candidate = inline == null ? null : new UpsertIntegrationApplicationCandidateModel { ExternalId = "c-9", FirstName = "A", LastName = "B", Email = "a@b.com" },
            JobExternalId = OwnJob,
        };

        await Assert.ThrowsAsync<RequestValidationException>(() => Applications(ClientA).Upsert("a-1", model));
    }

    [Fact]
    public async Task Upsert_NeedsExactlyOneJobForm()
    {
        var both = Apply();
        both.PostingId = Guid.NewGuid();
        var neither = Apply(job: null);

        await Assert.ThrowsAsync<RequestValidationException>(() => Applications(ClientA).Upsert("a-1", both));
        await Assert.ThrowsAsync<RequestValidationException>(() => Applications(ClientA).Upsert("a-1", neither));
    }

    [Fact]
    public async Task Upsert_ValidatesTheBody()
    {
        await Arrange(ClientA);
        var service = Applications(ClientA);

        await Assert.ThrowsAsync<RequestValidationException>(() => service.Upsert("bad id!", Apply()));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.Upsert("a-1", Apply(coverLetter: new string('x', 10_001))));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.Upsert("a-1", Apply(source: new string('x', 101))));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.Upsert("a-1", Apply(appliedAt: DateTime.UtcNow.AddHours(1))));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.Upsert("a-1", Apply(
            supplemental: Enumerable.Range(0, 51).Select(i => new IntegrationSupplementalAnswerModel { Question = $"q{i}", Answer = "a" }).ToList())));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.Upsert("a-1", Apply(
            supplemental: [new IntegrationSupplementalAnswerModel { Question = " ", Answer = "a" }])));
        Assert.Equal(0, TicketCount());
    }

    [Fact]
    public async Task Upsert_SourceLongerThanTheColumnWithTheLabel_IsRefusedNotCut()
    {
        await Arrange(ClientA);

        await Assert.ThrowsAsync<RequestValidationException>(() => Applications(ClientA).Upsert("a-1", Apply(source: new string('x', 96))));
        Assert.Equal(0, TicketCount());
    }

    // ---------- rule 1: which job ----------

    [Fact]
    public async Task Upsert_UnknownAnotherClientsAndNativeJobs_AreTheSame404JobNotFound()
    {
        await Arrange(ClientA);
        await Jobs(ClientB).Upsert("b-job", Push());
        SeedNativeJob(isPosted: true, externalId: "native-1");

        foreach (var job in new[] { "nope", "b-job", "native-1" })
        {
            var ex = await Assert.ThrowsAsync<CodedNotFoundException>(() => Applications(ClientA).Upsert($"a-{job}", Apply(job: job)));
            Assert.Equal("job_not_found", ex.Code);
        }

        Assert.Equal(0, TicketCount());
    }

    [Fact]
    public async Task Upsert_CancelledOwnJob_Is404_ButOnHoldClosedAndFilledAreAccepted()
    {
        await Arrange(ClientA, status: IntegrationJobStatusConstants.Cancelled);
        await Assert.ThrowsAsync<CodedNotFoundException>(() => Applications(ClientA).Upsert("a-1", Apply()));

        foreach (var (status, index) in new[] { IntegrationJobStatusConstants.OnHold, IntegrationJobStatusConstants.Closed, IntegrationJobStatusConstants.Filled }.Select((s, i) => (s, i)))
        {
            await Jobs(ClientA).Upsert(OwnJob, Push(status: status));
            var result = await Applications(ClientA).Upsert($"a-{index}", Apply(candidate: "c-1"));
            Assert.True(result.Created);
            await MoveToRejected(result.Id);
        }
    }

    private async Task MoveToRejected(Guid ticketId)
        => await Move(ticketId, StageOf("Rejected"), AddOutcomeReason($"r-{Guid.NewGuid():N}", StageKindConstants.Rejected));

    // ---------- replay and create-once (rule 4) ----------

    [Fact]
    public async Task Upsert_SameRequestAgain_Returns200WithTheStoredApplication_AndWritesNothing()
    {
        await Arrange(ClientA);
        var first = await Applications(ClientA).Upsert("a-1", Apply(coverLetter: "one"));

        var second = await Applications(ClientA).Upsert("a-1", Apply(coverLetter: "two"));

        Assert.True(first.Created);
        Assert.False(second.Created);
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, TicketCount());
        Assert.Equal("one", TicketRow(first.Id).ExternalSubmission!.CoverLetter);   // create-once: a replay never rewrites
    }

    [Fact]
    public async Task Upsert_ReplayIsStillAcceptedAfterTheJobWasCancelled()
    {
        await Arrange(ClientA);
        var first = await Applications(ClientA).Upsert("a-1", Apply());
        await Jobs(ClientA).Upsert(OwnJob, Push(status: IntegrationJobStatusConstants.Cancelled));

        var replay = await Applications(ClientA).Upsert("a-1", Apply());

        Assert.Equal(first.Id, replay.Id);
        Assert.False(replay.Created);
    }

    [Fact]
    public async Task Upsert_SameIdWithAnotherCandidateOrJob_Is409ApplicationExternalIdConflict()
    {
        await Arrange(ClientA);
        await Candidates(ClientA).Upsert("c-2", Person("second@example.com", "Sam", "Ng"));
        await Jobs(ClientA).Upsert("other-job", Push(title: "Other"));
        await Applications(ClientA).Upsert("a-1", Apply());

        var otherCandidate = await Assert.ThrowsAsync<ConflictException>(() => Applications(ClientA).Upsert("a-1", Apply(candidate: "c-2")));
        var otherJob = await Assert.ThrowsAsync<ConflictException>(() => Applications(ClientA).Upsert("a-1", Apply(job: "other-job")));

        Assert.Equal("application_external_id_conflict", otherCandidate.Code);
        Assert.Equal("application_external_id_conflict", otherJob.Code);
        Assert.Equal(1, TicketCount());
    }

    [Fact]
    public async Task Upsert_TheSameExternalIdOfTwoClients_AreTwoSeparateApplications()
    {
        await Arrange(ClientA);
        await Arrange(ClientB, email: "dana@example.com");

        var a = await Applications(ClientA).Upsert("shared-id", Apply());
        var b = await Applications(ClientB).Upsert("shared-id", Apply());

        Assert.NotEqual(a.Id, b.Id);
        Assert.Equal(ClientA, TicketRow(a.Id).IntegrationClientId);
        Assert.Equal(ClientB, TicketRow(b.Id).IntegrationClientId);
    }

    // ---------- rule 5: one live application ----------

    [Fact]
    public async Task Upsert_LiveApplicationUnderAnotherReference_Is409DuplicateApplication_WithTheExistingId()
    {
        await Arrange(ClientA);
        var first = await Applications(ClientA).Upsert("a-1", Apply());

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Applications(ClientA).Upsert("a-2", Apply()));

        Assert.Equal("duplicate_application", ex.Code);
        Assert.Equal(first.Id, ex.Extensions!["existingApplicationId"]);
        Assert.Equal(1, TicketCount());
    }

    [Fact]
    public async Task Upsert_LiveApplicationThatAStaffMemberOrAnotherClientCreated_Is409_WithoutRevealingItsId()
    {
        var jobId = await Arrange(ClientA);
        // A recruiter's own ticket for the same person and job.
        Guid candidateId;
        using (var context = OpenTenantContext())
            candidateId = context.ExternalReference.Single(x => x.EntityType == ExternalEntityTypeConstants.Candidate).LocalId;
        SeedTicketFor(candidateId, jobId);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Applications(ClientA).Upsert("a-1", Apply()));

        Assert.Equal("duplicate_application", ex.Code);
        Assert.Null(ex.Extensions);
    }

    [Fact]
    public async Task Upsert_AfterTheFirstApplicationEnded_TheCandidateMayApplyAgain()
    {
        await Arrange(ClientA);
        var first = await Applications(ClientA).Upsert("a-1", Apply());
        await MoveToRejected(first.Id);

        var second = await Applications(ClientA).Upsert("a-2", Apply());

        Assert.True(second.Created);
        Assert.NotEqual(first.Id, second.Id);
    }

    private Guid SeedTicketFor(Guid candidateId, Guid jobId)
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Job.Single(x => x.Id == jobId).PipelineId;
        var ticket = new TenantEntity.Ticket
        {
            Title = "Staff created",
            CandidateId = candidateId,
            JobId = jobId,
            CurrentStageId = context.PipelineStage.Where(x => x.PipelineId == pipelineId).OrderBy(x => x.Ordinal).First().Id,
            CurrentStageEnteredAt = DateTime.UtcNow,
            PortalToken = Guid.NewGuid().ToString("N"),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();
        return ticket.Id;
    }

    // ---------- postings and screener answers (rules 1 and 2) ----------

    [Fact]
    public async Task Upsert_PostingWithoutTheOptIn_Is403PostingsNotEnabled()
    {
        var posting = SeedNativeJob(isPosted: true);
        await Candidates(ClientA).Upsert("c-1", Person());

        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => Applications(ClientA).Upsert("a-1", Apply(job: null, posting: posting.Id)));

        Assert.Equal("postings_not_enabled", ex.Code);
    }

    [Fact]
    public async Task Upsert_VisiblePosting_CreatesAnApplication_WithTheAnswersOnTheTicket()
    {
        EnablePostings(ClientA);
        var posting = SeedNativeJob(isPosted: true);
        var years = SeedQuestion(posting.Id, "Years of experience", required: true);
        var extra = SeedQuestion(posting.Id, "Anything else?", required: false);
        await Candidates(ClientA).Upsert("c-1", Person());

        var result = await Applications(ClientA).Upsert("a-1", Apply(job: null, posting: posting.Id,
            answers: new Dictionary<Guid, string?> { [years] = "5 years", [extra] = "  " }));

        Assert.Equal(posting.Id, result.PostingId);
        Assert.Null(result.JobExternalId);
        var values = TicketRow(result.Id).CustomFieldValues;
        Assert.Equal("5 years", values[years]);
        Assert.Null(values[extra]);
    }

    [Fact]
    public async Task Upsert_Posting_RequiredQuestionsMustBeAnswered_AndUnknownKeysAreRefused()
    {
        EnablePostings(ClientA);
        var posting = SeedNativeJob(isPosted: true);
        var required = SeedQuestion(posting.Id, "Licence number", required: true);
        var overriddenOptional = SeedQuestion(posting.Id, "Optional by override", required: true, requiredOverride: false);
        var confidential = SeedQuestion(posting.Id, "Salary history", confidential: true);
        await Candidates(ClientA).Upsert("c-1", Person());
        var service = Applications(ClientA);

        await Assert.ThrowsAsync<RequestValidationException>(() => service.Upsert("a-1", Apply(job: null, posting: posting.Id)));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.Upsert("a-1", Apply(job: null, posting: posting.Id,
            answers: new Dictionary<Guid, string?> { [required] = " " })));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.Upsert("a-1", Apply(job: null, posting: posting.Id,
            answers: new Dictionary<Guid, string?> { [required] = "x", [Guid.NewGuid()] = "unknown" })));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.Upsert("a-1", Apply(job: null, posting: posting.Id,
            answers: new Dictionary<Guid, string?> { [required] = "x", [confidential] = "hidden question" })));
        Assert.Equal(0, TicketCount());

        // The override makes the second question optional, so this one is fine.
        var ok = await service.Upsert("a-1", Apply(job: null, posting: posting.Id, answers: new Dictionary<Guid, string?> { [required] = "L-1" }));
        Assert.True(ok.Created);
        Assert.NotNull(overriddenOptional);
    }

    [Fact]
    public async Task Upsert_OwnJob_TakesNoScreenerAnswers()
    {
        await Arrange(ClientA);

        await Assert.ThrowsAsync<RequestValidationException>(() => Applications(ClientA).Upsert("a-1", Apply(answers: new Dictionary<Guid, string?> { [Guid.NewGuid()] = "x" })));
    }

    [Fact]
    public async Task Upsert_PostingThatIsNotVisibleNow_Is404JobNotFound()
    {
        EnablePostings(ClientA);
        await Candidates(ClientA).Upsert("c-1", Person());

        foreach (var posting in new[]
        {
            SeedNativeJob(isPosted: false).Id,
            SeedNativeJob(isPosted: true, isOpen: false).Id,
            SeedNativeJob(isPosted: true, isConfidential: true).Id,
            Guid.NewGuid(),
        })
        {
            var ex = await Assert.ThrowsAsync<CodedNotFoundException>(() => Applications(ClientA).Upsert($"a-{posting}", Apply(job: null, posting: posting)));
            Assert.Equal("job_not_found", ex.Code);
        }
    }

    [Fact]
    public async Task Upsert_PostingThatIsAnotherClientsExternalJob_Is409ApplyOnSourceSite()
    {
        EnablePostings(ClientA);
        var theirs = await Jobs(ClientB).Upsert("b-job", Push(post: true));
        await Candidates(ClientA).Upsert("c-1", Person());

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Applications(ClientA).Upsert("a-1", Apply(job: null, posting: theirs.Id)));

        Assert.Equal("apply_on_source_site", ex.Code);
        Assert.Equal(0, TicketCount());
    }

    [Fact]
    public async Task Upsert_PostingThatIsTheClientsOwnJob_IsToldToUseJobExternalId()
    {
        EnablePostings(ClientA);
        var own = await Jobs(ClientA).Upsert(OwnJob, Push(post: true));
        await Candidates(ClientA).Upsert("c-1", Person());

        await Assert.ThrowsAsync<RequestValidationException>(() => Applications(ClientA).Upsert("a-1", Apply(job: null, posting: own.Id)));
    }

    // ---------- rule 3: the blocklist and heuristics ----------

    private void Block(SpamBlocklistEntryTypeConstants type, string value)
    {
        using var context = OpenTenantContext();
        context.SpamBlocklistEntry.Add(new TenantEntity.SpamBlocklistEntry { Type = type, Value = value, AddedByUserId = Guid.NewGuid() });
        context.SaveChanges();
    }

    [Theory]
    [InlineData(SpamBlocklistEntryTypeConstants.Email, "dana@example.com")]
    [InlineData(SpamBlocklistEntryTypeConstants.EmailDomain, "example.com")]
    public async Task Upsert_BlocklistedEmailOrDomain_Is403Blocked_ForBothCandidateForms_AndWritesNoCandidate(SpamBlocklistEntryTypeConstants type, string value)
    {
        await Jobs(ClientA).Upsert(OwnJob, Push());
        await Candidates(ClientA).Upsert("c-known", Person("known@elsewhere.org"));
        Block(type, value);
        Block(SpamBlocklistEntryTypeConstants.Email, "known@elsewhere.org");

        var inline = new UpsertIntegrationApplicationModel
        {
            Candidate = new UpsertIntegrationApplicationCandidateModel { ExternalId = "c-new", FirstName = "Dana", LastName = "Reyes", Email = "Dana@Example.com" },
            JobExternalId = OwnJob,
        };
        var byInline = await Assert.ThrowsAsync<CodedForbiddenException>(() => Applications(ClientA).Upsert("a-1", inline));
        var byReference = await Assert.ThrowsAsync<CodedForbiddenException>(() => Applications(ClientA).Upsert("a-2", Apply(candidate: "c-known")));

        Assert.Equal("blocked", byInline.Code);
        Assert.Equal("blocked", byReference.Code);
        Assert.Equal(0, TicketCount());
        await Assert.ThrowsAsync<CodedNotFoundException>(() => Candidates(ClientA).Get("c-new"));   // nothing was written for the blocked inline candidate
    }

    [Fact]
    public async Task Upsert_IpAddressBlocklistEntries_NeverApplyToAMachineCaller()
    {
        await Arrange(ClientA);
        foreach (var ip in new[] { "127.0.0.1", "::1", "10.0.0.1" })
            Block(SpamBlocklistEntryTypeConstants.IpAddress, ip);

        var result = await Applications(ClientA).Upsert("a-1", Apply());

        Assert.True(result.Created);
    }

    [Fact]
    public async Task Upsert_HeuristicsFlagTheTicketButNeverBlock_AndIpVelocityIsSkipped()
    {
        // Cross-job duplicate heuristic: the same person applying to a third job flags that ticket (still created).
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ApplicationIntegrityIpVelocityThreshold"] = "1",   // would flag every second ticket from one IP if it were used
            ["ApplicationIntegrityCrossJobDuplicateThreshold"] = "2",   // counts the tickets that exist BEFORE this one
        }).Build();
        await Candidates(ClientA).Upsert("c-1", Person());
        var applications = Applications(ClientA, configuration);
        var flags = new List<bool>();
        foreach (var job in new[] { "j1", "j2", "j3" })
        {
            await Jobs(ClientA).Upsert(job, Push(title: job));
            var result = await applications.Upsert($"a-{job}", Apply(job: job));
            flags.Add(TicketRow(result.Id).IntegrityFlagged);
        }

        Assert.Equal([false, false, true], flags);
        Assert.Equal(3, TicketCount());
    }

    [Fact]
    public async Task IntegrityService_NullIpSkipsIpEntriesAndIpVelocity_ButKeepsTheOtherChecks_AndIgnoresMachineAuditRows()
    {
        var integrity = GetService<Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services.ApplicationIntegrityService>(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ApplicationIntegrityIpVelocityThreshold"] = "2" }).Build());
        Block(SpamBlocklistEntryTypeConstants.IpAddress, "203.0.113.9");
        Block(SpamBlocklistEntryTypeConstants.EmailDomain, "spam.test");
        using (var context = OpenTenantContext())
        {
            for (var i = 0; i < 4; i++)
            {
                context.AuditEntry.Add(new TenantEntity.AuditEntry
                {
                    SubjectType = AuditSubjectTypeConstants.Ticket,
                    SubjectId = Guid.NewGuid(),
                    Action = AuditActionConstants.Create,
                    IpAddress = "203.0.113.9",
                    OccurredAt = DateTime.UtcNow,
                    ActorIntegrationClientId = i == 0 ? null : ClientA,
                    DataClass = DataClassConstants.Recruiting,
                    PurposeCode = PurposeCodeConstants.RoutineRecruiting,
                    RequestId = "req",
                });
            }

            context.SaveChanges();
        }

        Assert.False(await integrity.IsBlocklisted("a@fine.test", ipAddress: null));
        Assert.True(await integrity.IsBlocklisted("a@fine.test", ipAddress: "203.0.113.9"));
        Assert.True(await integrity.IsBlocklisted("a@spam.test", ipAddress: null));
        Assert.Null(await integrity.EvaluateHeuristics(Guid.NewGuid(), Guid.NewGuid(), "a@fine.test", null, ipAddress: null));
        // A person on the career site from the same address: only the ONE staff/public audit row counts, not the board's three.
        Assert.Null(await integrity.EvaluateHeuristics(Guid.NewGuid(), Guid.NewGuid(), "a@fine.test", null, ipAddress: "203.0.113.9"));
    }

    // ---------- get, feed, isolation (rule 6 of 6.6) ----------

    [Fact]
    public async Task Get_ReturnsTheCurrentStatus_WithTheCandidateFacingStageLabel_NeverTheInternalName()
    {
        await Arrange(ClientA);
        var created = await Applications(ClientA).Upsert("a-1", Apply());
        using (var context = OpenTenantContext())
        {
            context.PipelineStage.Single(x => x.Name == "Screening").CandidateFacingName = "We are reviewing you";
            context.SaveChanges();
        }

        await Move(created.Id, StageOf("Screening"));
        var screening = await Applications(ClientA).Get("a-1");
        await Move(created.Id, AddStage("Panel with the CFO (internal)", StageKindConstants.Active, StageMilestoneConstants.Interview, 12));
        var interview = await Applications(ClientA).Get("a-1");

        Assert.Equal("We are reviewing you", screening.StageLabel);
        Assert.Equal(IntegrationApplicationStatusConstants.InReview, screening.Status);
        Assert.Equal(StageMilestoneConstants.Screen, screening.Milestone);
        Assert.Equal("In Progress", interview.StageLabel);   // no candidate-facing name: the Kind-based fallback, never the internal name
        Assert.Equal(IntegrationApplicationStatusConstants.Interviewing, interview.Status);
    }

    [Fact]
    public async Task Get_AnotherClientsUnknownAndStaffCreatedApplications_Are404ApplicationNotFound()
    {
        var jobId = await Arrange(ClientA);
        await Applications(ClientA).Upsert("a-1", Apply());
        Guid candidateId;
        using (var context = OpenTenantContext())
            candidateId = context.ExternalReference.Single(x => x.EntityType == ExternalEntityTypeConstants.Candidate).LocalId;
        var staffTicket = SeedTicketFor(candidateId, SeedNativeJob(isPosted: true).Id);

        foreach (var (client, id) in new[] { (ClientB, "a-1"), (ClientA, "nope"), (ClientA, staffTicket.ToString()) })
        {
            var ex = await Assert.ThrowsAsync<CodedNotFoundException>(() => Applications(client).Get(id));
            Assert.Equal("application_not_found", ex.Code);
        }

        Assert.NotEqual(Guid.Empty, jobId);
    }

    [Fact]
    public async Task Get_APortalTokenOrHireHubTicketIdIsNotAnApplicationId()
    {
        await Arrange(ClientA);
        var created = await Applications(ClientA).Upsert("a-1", Apply());

        await Assert.ThrowsAsync<CodedNotFoundException>(() => Applications(ClientA).Get(created.Id.ToString()));
        await Assert.ThrowsAsync<CodedNotFoundException>(() => Applications(ClientA).Get(TicketRow(created.Id).PortalToken));
    }

    [Fact]
    public async Task Get_OutcomeReasonOnlyWhenTheCompanyShowsItToCandidates()
    {
        await Arrange(ClientA);
        var created = await Applications(ClientA).Upsert("a-1", Apply());
        await Move(created.Id, StageOf("Rejected"), AddOutcomeReason("Not enough experience", StageKindConstants.Rejected));

        var hidden = await Applications(ClientA).Get("a-1");
        ConfigureCompany(c => c.ShowOutcomeReasonToCandidates = true);
        var shown = await Applications(ClientA).Get("a-1");

        Assert.Equal(IntegrationApplicationStatusConstants.NotSelected, hidden.Status);
        Assert.Null(hidden.OutcomeReason);
        Assert.Equal("Not enough experience", shown.OutcomeReason);
    }

    [Fact]
    public async Task Get_PendingActions_ListAnOpenSlotOfferAndAnExtendedOffer_ButNotAfterTheApplicationEnds()
    {
        await Arrange(ClientA);
        var created = await Applications(ClientA).Upsert("a-1", Apply());
        using (var context = OpenTenantContext())
        {
            context.InterviewSlotOffer.Add(new TenantEntity.InterviewSlotOffer
            {
                TicketId = created.Id,
                Token = "slot-token",
                Status = InterviewSlotOfferStatusConstants.Open,
                ExpiresAt = DateTime.UtcNow.AddDays(2),
                CreatedByUserId = Guid.NewGuid(),
            });
            context.Offer.Add(new TenantEntity.Offer
            {
                TicketId = created.Id,
                Status = OfferStatusConstants.Extended,
                Token = "offer-token",
                ExtendedAt = DateTime.UtcNow,
            });
            context.SaveChanges();
        }

        var live = await Applications(ClientA).Get("a-1");
        await Move(created.Id, StageOf("Rejected"), AddOutcomeReason("No fit", StageKindConstants.Rejected));
        var ended = await Applications(ClientA).Get("a-1");

        Assert.Equal(2, live.PendingActions.Count);
        Assert.Contains(live.PendingActions, x => x.Kind == CandidatePendingActionKindConstants.ScheduleInterview
            && x.Url == $"{SiteBaseUrl}/careers/{TenantSlug}/scheduling/slot-token" && x.ExpiresAt.HasValue);
        Assert.Contains(live.PendingActions, x => x.Kind == CandidatePendingActionKindConstants.RespondToOffer
            && x.Url == $"{SiteBaseUrl}/careers/{TenantSlug}/offers/offer-token");
        Assert.Empty(ended.PendingActions);
    }

    [Fact]
    public async Task Get_WithoutAPublicSiteBaseUrl_HasNullUrls()
    {
        await Arrange(ClientA);
        await Applications(ClientA).Upsert("a-1", Apply());

        var result = await Applications(ClientA, withBaseUrl: false).Get("a-1");

        Assert.Null(result.PortalUrl);
    }

    [Fact]
    public async Task List_ShowsOnlyThisClientsApplications_NotStaffOrOtherClientTickets()
    {
        await Arrange(ClientA);
        await Arrange(ClientB, email: "dana@example.com");
        var a = await Applications(ClientA).Upsert("a-1", Apply());
        await Applications(ClientB).Upsert("b-1", Apply());
        Guid candidateId;
        using (var context = OpenTenantContext())
            candidateId = context.ExternalReference.First(x => x.EntityType == ExternalEntityTypeConstants.Candidate).LocalId;
        SeedTicketFor(candidateId, SeedNativeJob(isPosted: true).Id);

        var feed = await Applications(ClientA).List(new ListIntegrationApplicationsModel());

        var item = Assert.Single(feed.Items);
        Assert.Equal(a.Id, item.Id);
        Assert.Equal(1, feed.TotalItems);
        Assert.False(feed.HasMore);
        Assert.Equal(item.UpdatedAt, feed.NextUpdatedSince);
        Assert.Single((await Applications(ClientB).List(new ListIntegrationApplicationsModel())).Items);
    }

    [Fact]
    public async Task List_PagesUpdatedSinceIsInclusive_AndOrdersByChange()
    {
        await Jobs(ClientA).Upsert(OwnJob, Push());
        var ids = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            await Candidates(ClientA).Upsert($"c-{i}", Person($"p{i}@example.com", $"P{i}"));
            ids.Add((await Applications(ClientA).Upsert($"a-{i}", Apply(candidate: $"c-{i}"))).Id);
            await Task.Delay(5);
        }

        var service = Applications(ClientA);
        var first = await service.List(new ListIntegrationApplicationsModel { PageSize = 2 });
        var second = await service.List(new ListIntegrationApplicationsModel { PageSize = 2, Page = 2 });
        var since = await service.List(new ListIntegrationApplicationsModel { UpdatedSince = second.Items.Single().UpdatedAt });
        var later = await service.List(new ListIntegrationApplicationsModel { UpdatedSince = second.Items.Single().UpdatedAt.AddMilliseconds(1) });

        Assert.Equal(ids.Take(2), first.Items.Select(x => x.Id));
        Assert.True(first.HasMore);
        Assert.Equal(3, first.TotalItems);
        Assert.Equal(first.Items.Max(x => x.UpdatedAt), first.NextUpdatedSince);
        Assert.Equal(ids.Skip(2), second.Items.Select(x => x.Id));
        Assert.False(second.HasMore);
        Assert.Equal(ids.Skip(2), since.Items.Select(x => x.Id));   // inclusive
        Assert.Empty(later.Items);
        Assert.Equal(second.Items.Single().UpdatedAt.AddMilliseconds(1), later.NextUpdatedSince);   // an empty page echoes the request's cursor
    }

    [Fact]
    public async Task List_StatusFilter_ReturnsOnlyMatchingApplications()
    {
        await Jobs(ClientA).Upsert(OwnJob, Push());
        var ids = new Dictionary<string, Guid>();
        foreach (var name in new[] { "new", "interview", "offer", "rejected" })
        {
            await Candidates(ClientA).Upsert($"c-{name}", Person($"{name}@example.com", name));
            ids[name] = (await Applications(ClientA).Upsert($"a-{name}", Apply(candidate: $"c-{name}"))).Id;
        }

        await Move(ids["interview"], StageOf("Interview"));
        await Move(ids["offer"], StageOf("Offer"));
        await Move(ids["rejected"], StageOf("Rejected"), AddOutcomeReason("No", StageKindConstants.Rejected));

        async Task<List<Guid>> Ids(IntegrationApplicationStatusConstants status)
            => (await Applications(ClientA).List(new ListIntegrationApplicationsModel { Status = status })).Items.Select(x => x.Id).ToList();

        Assert.Equal([ids["new"]], await Ids(IntegrationApplicationStatusConstants.InReview));
        Assert.Equal([ids["interview"]], await Ids(IntegrationApplicationStatusConstants.Interviewing));
        Assert.Equal([ids["offer"]], await Ids(IntegrationApplicationStatusConstants.Offered));
        Assert.Equal([ids["rejected"]], await Ids(IntegrationApplicationStatusConstants.NotSelected));
        Assert.Empty(await Ids(IntegrationApplicationStatusConstants.Hired));
        Assert.Empty(await Ids(IntegrationApplicationStatusConstants.Withdrawn));
        Assert.Empty(await Ids(IntegrationApplicationStatusConstants.OnHold));
    }

    [Fact]
    public async Task List_RejectsBadPaging()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => Applications(ClientA).List(new ListIntegrationApplicationsModel { PageSize = 201 }));
        await Assert.ThrowsAsync<RequestValidationException>(() => Applications(ClientA).List(new ListIntegrationApplicationsModel { Page = 0 }));
    }

    [Fact]
    public async Task AStageMove_MovesTheApplicationsUpdatedAt_SoTheFeedShowsIt()
    {
        await Arrange(ClientA);
        var created = await Applications(ClientA).Upsert("a-1", Apply());
        var before = (await Applications(ClientA).Get("a-1")).UpdatedAt;
        await Task.Delay(20);

        await Move(created.Id, StageOf("Screening"));

        var after = (await Applications(ClientA).Get("a-1")).UpdatedAt;
        Assert.True(after > before, $"UpdatedAt did not move: {before:O} -> {after:O}");
        var feed = await Applications(ClientA).List(new ListIntegrationApplicationsModel { UpdatedSince = before.AddMilliseconds(1) });
        Assert.Equal(created.Id, Assert.Single(feed.Items).Id);
        Assert.Equal(after, feed.NextUpdatedSince);
    }

    // ---------- candidate GET carries the applications ----------

    [Fact]
    public async Task CandidateGet_ListsOnlyThisClientsApplications_OldestFirst()
    {
        var jobId = await Arrange(ClientA);
        await Arrange(ClientB, email: "dana@example.com");
        var first = await Applications(ClientA).Upsert("a-1", Apply());
        await MoveToRejected(first.Id);
        await Task.Delay(5);
        var second = await Applications(ClientA).Upsert("a-2", Apply());
        await Applications(ClientB).Upsert("b-1", Apply());
        Guid candidateId;
        using (var context = OpenTenantContext())
            candidateId = context.ExternalReference.First(x => x.EntityType == ExternalEntityTypeConstants.Candidate).LocalId;
        SeedTicketFor(candidateId, SeedNativeJob(isPosted: true).Id);

        var forA = await Candidates(ClientA).Get("c-1");
        var forB = await Candidates(ClientB).Get("c-1");
        var written = await Candidates(ClientA).Upsert("c-1", Person());

        Assert.Equal([first.Id, second.Id], forA.Applications!.Select(x => x.Id));
        Assert.Equal(["a-1", "a-2"], forA.Applications!.Select(x => x.ExternalId));
        Assert.All(forA.Applications!, x => Assert.Equal("c-1", x.CandidateExternalId));
        Assert.Equal("b-1", Assert.Single(forB.Applications!).ExternalId);
        Assert.Null(written.Applications);   // only GET carries them
        Assert.NotEqual(Guid.Empty, jobId);
    }

    [Fact]
    public async Task CandidateGet_WithNoApplications_HasAnEmptyList()
    {
        await Candidates(ClientA).Upsert("c-1", Person());

        Assert.Empty((await Candidates(ClientA).Get("c-1")).Applications!);
    }

    // ---------- withdraw ----------

    [Fact]
    public async Task Withdraw_MovesToTheLowestOrdinalWithdrawnStage_WithReasonNoteAndFirstWithdrawnOutcomeReason()
    {
        await Arrange(ClientA);
        var second = AddStage("Withdrawn late", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 9);
        var first = AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7, "You withdrew");
        var reason = AddOutcomeReason("Candidate withdrew", StageKindConstants.Withdrawn);
        AddOutcomeReason("Zzz other", StageKindConstants.Withdrawn);
        AddOutcomeReason("Not a withdrawn reason", StageKindConstants.Rejected);
        var created = await Applications(ClientA).Upsert("a-1", Apply());
        var before = created.UpdatedAt;
        await Task.Delay(20);

        var result = await Applications(ClientA).Withdraw("a-1", new WithdrawIntegrationApplicationModel { Reason = " Accepted another offer " });

        Assert.Equal(IntegrationApplicationStatusConstants.Withdrawn, result.Status);
        Assert.Equal(StageKindConstants.Withdrawn, result.StageKind);
        Assert.Equal("You withdrew", result.StageLabel);
        Assert.Equal(first, TicketRow(created.Id).CurrentStageId);
        Assert.NotEqual(second, TicketRow(created.Id).CurrentStageId);
        Assert.True(result.UpdatedAt > before);
        Assert.False(result.Created);
        using var context = OpenTenantContext();
        var transition = context.TicketStageTransition.Where(x => x.TicketId == created.Id).OrderBy(x => x.OccurredAt).ThenBy(x => x.CreatedTimestamp).Last();
        Assert.Equal("Accepted another offer", transition.Note);
        Assert.Equal(reason, transition.OutcomeReasonId);
        Assert.Equal(first, transition.ToStageId);
    }

    [Fact]
    public async Task Withdraw_WithoutABodyReasonOrWithdrawnOutcomeReason_StillWithdraws()
    {
        await Arrange(ClientA);
        AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7);
        await Applications(ClientA).Upsert("a-1", Apply());

        var result = await Applications(ClientA).Withdraw("a-1", new WithdrawIntegrationApplicationModel());

        Assert.Equal(IntegrationApplicationStatusConstants.Withdrawn, result.Status);
    }

    [Fact]
    public async Task Withdraw_AnAlreadyEndedApplication_Returns200AndChangesNothing()
    {
        await Arrange(ClientA);
        AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7);
        var created = await Applications(ClientA).Upsert("a-1", Apply());
        await MoveToRejected(created.Id);
        var before = await Applications(ClientA).Get("a-1");
        int Transitions() { using var c = OpenTenantContext(); return c.TicketStageTransition.Count(x => x.TicketId == created.Id); }
        var count = Transitions();

        var result = await Applications(ClientA).Withdraw("a-1", new WithdrawIntegrationApplicationModel { Reason = "too late" });
        var again = await Applications(ClientA).Withdraw("a-1", new WithdrawIntegrationApplicationModel());

        Assert.Equal(IntegrationApplicationStatusConstants.NotSelected, result.Status);
        Assert.Equal(before.UpdatedAt, result.UpdatedAt);
        Assert.Equal(IntegrationApplicationStatusConstants.NotSelected, again.Status);
        Assert.Equal(count, Transitions());
    }

    [Fact]
    public async Task Withdraw_Twice_IsIdempotent()
    {
        await Arrange(ClientA);
        AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7);
        var created = await Applications(ClientA).Upsert("a-1", Apply());

        var first = await Applications(ClientA).Withdraw("a-1", new WithdrawIntegrationApplicationModel { Reason = "one" });
        var second = await Applications(ClientA).Withdraw("a-1", new WithdrawIntegrationApplicationModel { Reason = "two" });

        using var context = OpenTenantContext();
        var withdrawnTransitions = context.TicketStageTransition.Count(x => x.TicketId == created.Id && x.ToStageId == TicketRow(created.Id).CurrentStageId);
        Assert.Equal(first.UpdatedAt, second.UpdatedAt);
        Assert.Equal(1, withdrawnTransitions);
    }

    [Fact]
    public async Task Withdraw_PipelineWithoutAWithdrawnStage_Is422NoWithdrawnStage()
    {
        await Arrange(ClientA);
        var created = await Applications(ClientA).Upsert("a-1", Apply());

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Applications(ClientA).Withdraw("a-1", new WithdrawIntegrationApplicationModel()));

        Assert.Equal("no_withdrawn_stage", ex.Code);
        Assert.Equal(StageOf("New"), TicketRow(created.Id).CurrentStageId);
    }

    [Fact]
    public async Task Withdraw_OnHoldApplication_CanBeWithdrawn()
    {
        await Arrange(ClientA);
        AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7);
        var hold = AddStage("Paused", StageKindConstants.OnHold, StageMilestoneConstants.Screen, 8);
        var created = await Applications(ClientA).Upsert("a-1", Apply());
        await Move(created.Id, hold);
        Assert.Equal(IntegrationApplicationStatusConstants.OnHold, (await Applications(ClientA).Get("a-1")).Status);

        var result = await Applications(ClientA).Withdraw("a-1", new WithdrawIntegrationApplicationModel());

        Assert.Equal(IntegrationApplicationStatusConstants.Withdrawn, result.Status);
    }

    [Fact]
    public async Task Withdraw_AnotherClientsUnknownAndStaffApplications_Are404ApplicationNotFound()
    {
        await Arrange(ClientA);
        AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7);
        var created = await Applications(ClientA).Upsert("a-1", Apply());

        await Assert.ThrowsAsync<CodedNotFoundException>(() => Applications(ClientB).Withdraw("a-1", new WithdrawIntegrationApplicationModel()));
        await Assert.ThrowsAsync<CodedNotFoundException>(() => Applications(ClientA).Withdraw("nope", new WithdrawIntegrationApplicationModel()));
        Assert.Equal(StageOf("New"), TicketRow(created.Id).CurrentStageId);
    }

    [Fact]
    public async Task Withdraw_ReasonLongerThanTheNoteColumn_Is422()
    {
        await Arrange(ClientA);
        AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7);
        await Applications(ClientA).Upsert("a-1", Apply());

        await Assert.ThrowsAsync<RequestValidationException>(() => Applications(ClientA).Withdraw("a-1",
            new WithdrawIntegrationApplicationModel { Reason = new string('x', WithdrawIntegrationApplicationModel.ReasonMaxLength + 1) }));
    }

    [Fact]
    public async Task Withdraw_ATransitionRuleThatRefusesIt_Is422WithdrawBlocked_AndMovesNothing()
    {
        await Arrange(ClientA);
        var withdrawn = AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7);
        var created = await Applications(ClientA).Upsert("a-1", Apply());
        var newStage = StageOf("New");
        using (var context = OpenTenantContext())
        {
            var transition = new TenantEntity.StageTransition
            {
                PipelineId = context.PipelineStage.Single(x => x.Id == newStage).PipelineId,
                FromStageId = newStage,
                ToStageId = withdrawn,
                Name = "Withdraw",
            };
            context.StageTransition.Add(transition);
            context.TransitionRule.Add(new TenantEntity.TransitionRule
            {
                StageTransitionId = transition.Id,
                RuleKind = RuleKindConstants.DaysInStageAtLeast,
                Phase = RulePhaseConstants.Condition,
                Config = new TenantEntity.TransitionRuleConfig { Days = 30 },
                ErrorMessage = "internal wording",
            });
            context.SaveChanges();
        }

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Applications(ClientA).Withdraw("a-1", new WithdrawIntegrationApplicationModel()));

        Assert.Equal("withdraw_blocked", ex.Code);
        Assert.Equal(newStage, TicketRow(created.Id).CurrentStageId);
    }

    // ---------- status mapping (6.5 table) ----------

    public static TheoryData<StageKindConstants, StageMilestoneConstants, IntegrationApplicationStatusConstants> StatusTable()
    {
        var data = new TheoryData<StageKindConstants, StageMilestoneConstants, IntegrationApplicationStatusConstants>();
        foreach (var milestone in Enum.GetValues<StageMilestoneConstants>())
        {
            data.Add(StageKindConstants.Active, milestone, milestone switch
            {
                StageMilestoneConstants.Interview or StageMilestoneConstants.Onsite => IntegrationApplicationStatusConstants.Interviewing,
                StageMilestoneConstants.Offer => IntegrationApplicationStatusConstants.Offered,
                _ => IntegrationApplicationStatusConstants.InReview,
            });
            data.Add(StageKindConstants.Hired, milestone, IntegrationApplicationStatusConstants.Hired);
            data.Add(StageKindConstants.Rejected, milestone, IntegrationApplicationStatusConstants.NotSelected);
            data.Add(StageKindConstants.Withdrawn, milestone, IntegrationApplicationStatusConstants.Withdrawn);
            data.Add(StageKindConstants.OnHold, milestone, IntegrationApplicationStatusConstants.OnHold);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(StatusTable))]
    public void StatusMapper_FollowsTheSpecTable_AndTheDatabaseFilterAgreesWithIt(StageKindConstants kind, StageMilestoneConstants milestone, IntegrationApplicationStatusConstants expected)
    {
        Assert.Equal(expected, Nullref.HireHub.Services.Core.Features.Integration.Utilities.IntegrationApplicationStatusMapper.Map(kind, milestone));

        var ticket = new TenantEntity.Ticket { CurrentStage = new TenantEntity.PipelineStage { Kind = kind, Milestone = milestone } };
        foreach (var status in Enum.GetValues<IntegrationApplicationStatusConstants>())
        {
            var matches = Nullref.HireHub.Services.Core.Features.Integration.Utilities.IntegrationApplicationStatusMapper.Matches(status).Compile()(ticket);
            Assert.Equal(status == expected, matches);
        }
    }

    [Fact]
    public void StatusMapper_CoversEveryKindOnTheStatusEnum()
    {
        Assert.Equal(Enum.GetValues<IntegrationApplicationStatusConstants>().Length,
            Enum.GetValues<StageKindConstants>().SelectMany(k => Enum.GetValues<StageMilestoneConstants>().Select(m =>
                Nullref.HireHub.Services.Core.Features.Integration.Utilities.IntegrationApplicationStatusMapper.Map(k, m))).Distinct().Count());
    }

    // ---------- no automations (owner decision 2026-09-29) ----------

    private void ArrangeAutomations(params AutomationTriggerKindConstants[] kinds)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault();
        if (company == null)
        {
            company = new TenantEntity.Company { Name = "Acme" };
            context.Company.Add(company);
        }

        company.AutomationsEnabled = true;
        foreach (var kind in kinds)
        {
            var rule = new TenantEntity.AutomationRule
            {
                Name = $"rule-{kind}",
                TriggerKind = kind,
                IsActive = true,
                TriggerDays = kind == AutomationTriggerKindConstants.DaysInStageAtLeast ? 0 : null,
            };
            context.AutomationRule.Add(rule);
            context.SaveChanges();
            context.AutomationAction.Add(new TenantEntity.AutomationAction
            {
                AutomationRuleId = rule.Id,
                ActionKind = AutomationActionKindConstants.AddNote,
                Ordinal = 0,
                Config = new TenantEntity.AutomationActionConfig { Value = "automated note" },
            });
        }

        context.SaveChanges();
    }

    private int AutomationRuns()
    {
        using var context = OpenTenantContext();
        return context.AutomationRun.Count();
    }

    [Fact]
    public async Task NoAutomationFires_ForIntegrationCandidatesApplicationsWithdrawalsOrStaffActionsOnThem()
    {
        var all = Enum.GetValues<AutomationTriggerKindConstants>();
        ArrangeAutomations(all);
        AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7);
        await Jobs(ClientA).Upsert(OwnJob, Push());
        await Jobs(ClientA).Upsert("j2", Push(title: "Second"));

        // The board's own traffic.
        var candidate = await Candidates(ClientA).Upsert("c-1", Person());
        var created = await Applications(ClientA).Upsert("a-1", Apply());
        await Applications(ClientA).Upsert("a-inline", new UpsertIntegrationApplicationModel
        {
            Candidate = new UpsertIntegrationApplicationCandidateModel { ExternalId = "c-2", FirstName = "Eli", LastName = "Park", Email = "eli@example.com" },
            JobExternalId = "j2",
        });
        await Applications(ClientA).Withdraw("a-1", new WithdrawIntegrationApplicationModel { Reason = "changed my mind" });

        // A recruiter working an integration application, and tagging an integration candidate.
        var second = await Applications(ClientA).Get("a-inline");
        await Move(second.Id, StageOf("Screening"));
        var tagged = await AddTag(candidate.CandidateId);

        using var context = OpenTenantContext();
        Assert.Equal(0, AutomationRuns());
        Assert.Empty(context.CandidateNote);
        Assert.True(tagged);
        Assert.NotEqual(Guid.Empty, created.Id);
    }

    [Fact]
    public async Task TheAutomationRulesThemselvesWork_ForANativeTicketAndCandidate()
    {
        // The control for the test above: the very same rules DO fire for a career-site-style ticket and a native candidate, so
        // the zero above is the guard, not a broken fixture.
        ArrangeAutomations(AutomationTriggerKindConstants.TicketEnteredStage, AutomationTriggerKindConstants.TagApplied);
        var job = SeedNativeJob(isPosted: true);
        var ticketId = SeedTicket(job.Id);
        Guid candidateId;
        using (var context = OpenTenantContext())
            candidateId = context.Ticket.Single(x => x.Id == ticketId).CandidateId;

        await Move(ticketId, StageOf("Screening"));
        await AddTag(candidateId);

        Assert.Equal(2, AutomationRuns());
    }

    [Fact]
    public async Task TheTimeBasedTriggerIsAlsoSkipped_ForAnIntegrationTicket_ButNotANativeOne()
    {
        ArrangeAutomations(AutomationTriggerKindConstants.DaysInStageAtLeast);
        await Arrange(ClientA);
        var integration = await Applications(ClientA).Upsert("a-1", Apply());
        var native = SeedTicket(SeedNativeJob(isPosted: true).Id);
        var trigger = GetAutomationTriggerService();

        await trigger.Fire(AutomationTriggerKindConstants.DaysInStageAtLeast, ticketId: integration.Id);
        Assert.Equal(0, AutomationRuns());

        await trigger.Fire(AutomationTriggerKindConstants.DaysInStageAtLeast, ticketId: native);
        Assert.Equal(1, AutomationRuns());
    }

    private async Task<bool> AddTag(Guid candidateId)
    {
        var service = GetService<Nullref.HireHub.Services.Core.Features.Candidate.Services.CandidateService>(
            GetService<Nullref.HireHub.Services.Core.Features.Audit.Services.AuditService>(), new FakeResumeStorageService(),
            new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());
        await service.AddTag(candidateId, new Nullref.HireHub.Services.Core.Features.Candidate.Models.AddCandidateTagModel { Tag = $"tag-{Guid.NewGuid():N}"[..20] });
        return true;
    }

    // ---------- UpsertBatch (POST /applications:batch) ----------

    private static BatchIntegrationApplicationItemModel AppItem(
        string externalId, string? candidate = "c-1", string? job = OwnJob, Guid? posting = null, UpsertIntegrationApplicationCandidateModel? inline = null,
        string? coverLetter = null, Dictionary<Guid, string?>? answers = null)
        => new()
        {
            ExternalId = externalId,
            CandidateExternalId = inline == null ? candidate : null,
            Candidate = inline,
            JobExternalId = posting.HasValue ? null : job,
            PostingId = posting,
            CoverLetter = coverLetter,
            Answers = answers ?? [],
            SupplementalAnswers = [],
        };

    private static UpsertIntegrationApplicationCandidateModel Inline(string externalId, string email, string first = "Eli", string last = "Park")
        => new() { ExternalId = externalId, FirstName = first, LastName = last, Email = email };

    private static BatchUpsertIntegrationApplicationsModel AppBatch(params BatchIntegrationApplicationItemModel[] items) => new() { Items = items.ToList() };

    private int CandidateCount(string? email = null)
    {
        using var context = OpenTenantContext();
        return email == null ? context.Candidate.Count() : context.Candidate.Count(x => x.Email == email);
    }

    private static void AssertFailed(IntegrationApplicationBatchItemResultModel item, string code, int status)
    {
        Assert.Equal(IntegrationBatchItemStatusConstants.Failed, item.Status);
        Assert.Null(item.Application);
        Assert.Equal(code, item.Error!.Code);
        Assert.Equal(status, item.Error!.Status);
    }

    [Fact]
    public async Task UpsertBatch_CreatesManyApplications_OneResultPerItemInOrder_LikeTheSingleRoute()
    {
        var jobId = await Arrange(ClientA);
        await Candidates(ClientA).Upsert("c-2", Person("second@example.com", "Sam", "Ng"));
        await Candidates(ClientA).Upsert("c-3", Person("third@example.com", "Tia", "Lo"));
        var appliedAt = new DateTime(2026, 9, 29, 13, 58, 0, DateTimeKind.Utc);
        var first = AppItem("a-1", "c-1", coverLetter: "  I love ortho.  ");
        first.Source = "Indeed";
        first.AppliedAt = appliedAt;

        var result = await Applications(ClientA).UpsertBatch(AppBatch(first, AppItem("a-2", "c-2"), AppItem("a-3", "c-3")));

        Assert.Equal(3, result.Succeeded);
        Assert.Equal(0, result.Failed);
        Assert.Equal(new[] { "a-1", "a-2", "a-3" }, result.Items.Select(x => x.ExternalId).ToArray());
        Assert.All(result.Items, x => Assert.Equal(IntegrationBatchItemStatusConstants.Created, x.Status));
        Assert.All(result.Items, x => Assert.True(x.Application!.Created));
        Assert.All(result.Items, x => Assert.Null(x.Error));
        Assert.Equal(new[] { "c-1", "c-2", "c-3" }, result.Items.Select(x => x.Application!.CandidateExternalId).ToArray());
        Assert.Equal(3, TicketCount());

        var ticket = TicketRow(result.Items[0].Application!.Id);
        Assert.Equal(ClientA, ticket.IntegrationClientId);
        Assert.Equal("Board A / Indeed", ticket.Source);
        Assert.Equal(jobId, ticket.JobId);
        Assert.Equal("I love ortho.", ticket.ExternalSubmission!.CoverLetter);
        Assert.Equal(appliedAt, ticket.ExternalSubmission.SubmittedAt);
        Assert.False(string.IsNullOrEmpty(ticket.PortalToken));
        Assert.Equal("Board A", TicketRow(result.Items[1].Application!.Id).Source);

        using var context = OpenTenantContext();
        Assert.All(result.Items, item =>
        {
            var created = TicketRow(item.Application!.Id);
            Assert.Equal(StageOf("New"), created.CurrentStageId);
            var transition = Assert.Single(context.TicketStageTransition.Where(x => x.TicketId == created.Id));
            Assert.Null(transition.FromStageId);
            Assert.Equal(created.CurrentStageId, transition.ToStageId);
            Assert.True(transition.IsAutomated);
            Assert.Null(transition.ActorUserId);
            var reference = Assert.Single(context.ExternalReference.Where(x => x.EntityType == ExternalEntityTypeConstants.Application && x.LocalId == created.Id));
            Assert.Equal((ClientA, item.ExternalId), (reference.IntegrationClientId, reference.ExternalId));
        });
    }

    [Fact]
    public async Task UpsertBatch_Response_MatchesWhatGetReturnsForTheSameApplicationAfterwards()
    {
        await Arrange(ClientA);
        await Candidates(ClientA).Upsert("c-2", Person("second@example.com", "Sam", "Ng"));
        await Applications(ClientA).Upsert("a-old", Apply(candidate: "c-2"));

        var result = await Applications(ClientA).UpsertBatch(AppBatch(
            AppItem("a-1", "c-1", coverLetter: "hello"),
            AppItem("a-old", "c-2"),
            AppItem("a-2", inline: Inline("c-9", "nine@example.com"))));

        Assert.Equal(new[] { IntegrationBatchItemStatusConstants.Created, IntegrationBatchItemStatusConstants.Ignored, IntegrationBatchItemStatusConstants.Created },
            result.Items.Select(x => x.Status).ToArray());
        foreach (var item in result.Items)
        {
            var fetched = await Applications(ClientA).Get(item.ExternalId);
            var answered = item.Application!;
            Assert.Equal(item.Status == IntegrationBatchItemStatusConstants.Created, answered.Created);

            // Only the flag that describes the call rather than the application may differ from a GET.
            answered.Created = fetched.Created;
            Assert.Equal(System.Text.Json.JsonSerializer.Serialize(fetched), System.Text.Json.JsonSerializer.Serialize(answered));
        }
    }

    [Fact]
    public async Task UpsertBatch_AnInlineCandidateSharedByTwoItems_IsUpsertedOnce_AndBothApplicationsUseIt()
    {
        await Jobs(ClientA).Upsert(OwnJob, Push());
        await Jobs(ClientA).Upsert("j2", Push(title: "Second job"));

        var result = await Applications(ClientA).UpsertBatch(AppBatch(
            AppItem("a-1", inline: Inline("c-77", "eli@example.com")),
            AppItem("a-2", candidate: "c-77", job: "j2"),
            AppItem("a-3", inline: Inline("c-77", "eli@example.com", first: "Elias"), job: "j3-missing")));

        Assert.Equal(2, result.Succeeded);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[0].Status);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[1].Status);
        AssertFailed(result.Items[2], "job_not_found", 404);
        Assert.Equal("c-77", result.Items[1].Application!.CandidateExternalId);
        Assert.Equal(TicketRow(result.Items[0].Application!.Id).CandidateId, TicketRow(result.Items[1].Application!.Id).CandidateId);
        Assert.Equal(1, CandidateCount("eli@example.com"));
        Assert.Equal(2, TicketCount());
    }

    [Fact]
    public async Task UpsertBatch_TheSameInlineCandidateOnTwoJobs_LeavesOnePerson_AndTheLastWriteWins()
    {
        await Jobs(ClientA).Upsert(OwnJob, Push());
        await Jobs(ClientA).Upsert("j2", Push(title: "Second job"));

        var result = await Applications(ClientA).UpsertBatch(AppBatch(
            AppItem("a-1", inline: Inline("c-77", "eli@example.com", first: "Eli")),
            AppItem("a-2", inline: Inline("c-77", "eli@example.com", first: "Elias"), job: "j2")));

        Assert.Equal(2, result.Succeeded);
        Assert.Equal(1, CandidateCount("eli@example.com"));
        Assert.Equal("Elias", (await Candidates(ClientA).Get("c-77")).FirstName);
        Assert.Equal(TicketRow(result.Items[0].Application!.Id).CandidateId, TicketRow(result.Items[1].Application!.Id).CandidateId);
    }

    [Fact]
    public async Task UpsertBatch_ItemsAreAppliedInOrder_AnInlineCandidateIsOnlyKnownToTheLaterItems()
    {
        await Jobs(ClientA).Upsert(OwnJob, Push());

        var result = await Applications(ClientA).UpsertBatch(AppBatch(
            AppItem("a-1", candidate: "c-77"),
            AppItem("a-2", inline: Inline("c-77", "eli@example.com")),
            AppItem("a-3", candidate: "c-77", job: "j-none")));

        AssertFailed(result.Items[0], "candidate_not_found", 404);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[1].Status);
        AssertFailed(result.Items[2], "job_not_found", 404);
        Assert.Equal(1, TicketCount());
    }

    // ---------- replay, duplicates and conflicts ----------

    [Fact]
    public async Task UpsertBatch_AnApplicationThatAlreadyExists_IsIgnoredWithTheStoredOne_AndNothingIsRewritten()
    {
        await Arrange(ClientA);
        await Candidates(ClientA).Upsert("c-2", Person("second@example.com", "Sam", "Ng"));
        var first = await Applications(ClientA).UpsertBatch(AppBatch(AppItem("a-1", coverLetter: "one")));

        var second = await Applications(ClientA).UpsertBatch(AppBatch(AppItem("a-1", coverLetter: "two"), AppItem("a-2", "c-2")));

        Assert.Equal(IntegrationBatchItemStatusConstants.Created, first.Items[0].Status);
        Assert.Equal(IntegrationBatchItemStatusConstants.Ignored, second.Items[0].Status);
        Assert.False(second.Items[0].Application!.Created);
        Assert.Equal(first.Items[0].Application!.Id, second.Items[0].Application!.Id);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, second.Items[1].Status);
        Assert.Equal(2, second.Succeeded);
        Assert.Equal(0, second.Failed);
        Assert.Equal(2, TicketCount());
        Assert.Equal("one", TicketRow(first.Items[0].Application!.Id).ExternalSubmission!.CoverLetter);   // create-once: a replay never rewrites
    }

    [Fact]
    public async Task UpsertBatch_ReplayOnly_IsStillAcceptedAfterTheJobWasCancelled_AndWritesNothing()
    {
        await Arrange(ClientA);
        var first = await Applications(ClientA).Upsert("a-1", Apply());
        await Jobs(ClientA).Upsert(OwnJob, Push(status: IntegrationJobStatusConstants.Cancelled));

        var result = await Applications(ClientA).UpsertBatch(AppBatch(AppItem("a-1")));

        Assert.Equal(IntegrationBatchItemStatusConstants.Ignored, result.Items.Single().Status);
        Assert.Equal(first.Id, result.Items.Single().Application!.Id);
        Assert.Equal(1, TicketCount());
    }

    [Fact]
    public async Task UpsertBatch_ReplayWithAnotherCandidateOrJob_FailsWith409ApplicationExternalIdConflict()
    {
        await Arrange(ClientA);
        await Candidates(ClientA).Upsert("c-2", Person("second@example.com", "Sam", "Ng"));
        await Jobs(ClientA).Upsert("other-job", Push(title: "Other"));
        await Applications(ClientA).Upsert("a-1", Apply());

        var result = await Applications(ClientA).UpsertBatch(AppBatch(
            AppItem("a-1", "c-2"),
            AppItem("a-1-x", "c-1", job: "other-job"),
            AppItem("a-1", "c-1", job: "other-job")));

        AssertFailed(result.Items[0], "application_external_id_conflict", 409);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[1].Status);
        AssertFailed(result.Items[2], "duplicate_in_batch", 422);   // the in-batch rule comes before the replay rule
        Assert.Equal(2, TicketCount());
    }

    [Fact]
    public async Task UpsertBatch_RepeatedExternalId_FailsTheLaterItemAsDuplicateInBatch_AndIdsAreCaseSensitive()
    {
        await Arrange(ClientA);
        await Candidates(ClientA).Upsert("c-2", Person("second@example.com", "Sam", "Ng"));
        await Candidates(ClientA).Upsert("c-3", Person("third@example.com", "Tia", "Lo"));

        var result = await Applications(ClientA).UpsertBatch(AppBatch(
            AppItem("abc", "c-1"),
            AppItem("ABC", "c-2"),
            AppItem("abc", "c-3")));

        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[0].Status);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[1].Status);
        AssertFailed(result.Items[2], "duplicate_in_batch", 422);
        Assert.Equal("abc", result.Items[2].ExternalId);
        Assert.Equal(2, result.Succeeded);
        Assert.Equal(1, result.Failed);
        Assert.Equal(2, TicketCount());
    }

    [Fact]
    public async Task UpsertBatch_LiveApplicationUnderAnotherReference_FailsWith409DuplicateApplication()
    {
        await Arrange(ClientA);
        await Candidates(ClientA).Upsert("c-2", Person("second@example.com", "Sam", "Ng"));
        var existing = await Applications(ClientA).Upsert("a-1", Apply());

        var result = await Applications(ClientA).UpsertBatch(AppBatch(AppItem("a-2", "c-1"), AppItem("a-3", "c-2")));

        AssertFailed(result.Items[0], "duplicate_application", 409);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[1].Status);
        Assert.Equal(2, TicketCount());
        Assert.Equal(existing.Id, (await Applications(ClientA).Get("a-1")).Id);
    }

    [Fact]
    public async Task UpsertBatch_TwoItemsForTheSameCandidateAndJob_TheSecondIsADuplicateApplication()
    {
        await Arrange(ClientA);

        var result = await Applications(ClientA).UpsertBatch(AppBatch(AppItem("a-1"), AppItem("a-2")));

        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[0].Status);
        AssertFailed(result.Items[1], "duplicate_application", 409);
        Assert.Equal(1, TicketCount());
    }

    [Fact]
    public async Task UpsertBatch_ALiveApplicationThatAStaffMemberCreated_Is409_AndAnEndedOneDoesNotBlock()
    {
        var jobId = await Arrange(ClientA);
        await Candidates(ClientA).Upsert("c-2", Person("second@example.com", "Sam", "Ng"));
        Guid candidateId;
        using (var context = OpenTenantContext())
            candidateId = context.ExternalReference.Single(x => x.EntityType == ExternalEntityTypeConstants.Candidate && x.ExternalId == "c-1").LocalId;
        SeedTicketFor(candidateId, jobId);
        var ended = await Applications(ClientA).Upsert("a-old", Apply(candidate: "c-2"));
        await MoveToRejected(ended.Id);

        var result = await Applications(ClientA).UpsertBatch(AppBatch(AppItem("a-1", "c-1"), AppItem("a-2", "c-2")));

        AssertFailed(result.Items[0], "duplicate_application", 409);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[1].Status);
        Assert.Equal(3, TicketCount());
    }

    [Fact]
    public async Task UpsertBatch_TheSameExternalIdsOfTwoClients_AreSeparateApplications()
    {
        await Arrange(ClientA);
        await Arrange(ClientB);
        await Applications(ClientB).Upsert("shared-id", Apply());

        var result = await Applications(ClientA).UpsertBatch(AppBatch(AppItem("shared-id")));

        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items.Single().Status);
        Assert.Equal(ClientA, TicketRow(result.Items.Single().Application!.Id).IntegrationClientId);
        Assert.Equal(ClientB, TicketRow((await Applications(ClientB).Get("shared-id")).Id).IntegrationClientId);
        Assert.Equal(2, TicketCount());
    }

    // ---------- per-item failures ----------

    [Fact]
    public async Task UpsertBatch_UnknownAnotherClientsNativeAndCancelledJobs_FailOnlyTheirItem_WithJobNotFound()
    {
        await Arrange(ClientA);
        await Candidates(ClientA).Upsert("c-2", Person("second@example.com", "Sam", "Ng"));
        await Jobs(ClientB).Upsert("b-job", Push());
        SeedNativeJob(externalId: "native-1");
        await Jobs(ClientA).Upsert("cancelled-job", Push(status: IntegrationJobStatusConstants.Cancelled));

        var result = await Applications(ClientA).UpsertBatch(AppBatch(
            AppItem("a-1", "c-1", job: "nope"),
            AppItem("a-2", "c-1", job: "b-job"),
            AppItem("a-3", "c-1", job: "native-1"),
            AppItem("a-4", "c-1", job: "cancelled-job"),
            AppItem("a-5", "c-2", job: OwnJob)));

        foreach (var failed in result.Items.Take(4))
            AssertFailed(failed, "job_not_found", 404);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[4].Status);
        Assert.Equal(1, result.Succeeded);
        Assert.Equal(4, result.Failed);
        Assert.Equal(1, TicketCount());
    }

    [Fact]
    public async Task UpsertBatch_APostingWithoutTheOptIn_FailsWith403_ButOnlyThoseItems()
    {
        var posting = SeedNativeJob(isPosted: true);
        await Arrange(ClientA);

        var result = await Applications(ClientA).UpsertBatch(AppBatch(AppItem("a-1", job: null, posting: posting.Id), AppItem("a-2")));

        AssertFailed(result.Items[0], "postings_not_enabled", 403);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[1].Status);
    }

    [Fact]
    public async Task UpsertBatch_PostingApplications_CheckTheScreenerAnswersPerItem_AndStoreThem()
    {
        EnablePostings(ClientA);
        var posting = SeedNativeJob(isPosted: true);
        var other = SeedNativeJob(title: "Other posting", isPosted: true);
        var years = SeedQuestion(posting.Id, "Years of experience", required: true);
        var extra = SeedQuestion(posting.Id, "Anything else?", required: false);
        await Candidates(ClientA).Upsert("c-1", Person());
        await Candidates(ClientA).Upsert("c-2", Person("second@example.com", "Sam", "Ng"));
        await Candidates(ClientA).Upsert("c-3", Person("third@example.com", "Tia", "Lo"));
        await Candidates(ClientA).Upsert("c-4", Person("fourth@example.com", "Uma", "Ray"));

        var result = await Applications(ClientA).UpsertBatch(AppBatch(
            AppItem("a-1", "c-1", job: null, posting: posting.Id, answers: new Dictionary<Guid, string?> { [years] = "5 years", [extra] = "  " }),
            AppItem("a-2", "c-2", job: null, posting: posting.Id),
            AppItem("a-3", "c-3", job: null, posting: posting.Id, answers: new Dictionary<Guid, string?> { [years] = "1", [Guid.NewGuid()] = "x" }),
            AppItem("a-4", "c-4", job: null, posting: other.Id)));

        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[0].Status);
        Assert.Equal(posting.Id, result.Items[0].Application!.PostingId);
        Assert.Null(result.Items[0].Application!.JobExternalId);
        var values = TicketRow(result.Items[0].Application!.Id).CustomFieldValues;
        Assert.Equal("5 years", values[years]);
        Assert.Null(values[extra]);
        AssertFailed(result.Items[1], "validation_failed", 422);
        AssertFailed(result.Items[2], "validation_failed", 422);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[3].Status);
        Assert.Equal(2, TicketCount());
    }

    [Fact]
    public async Task UpsertBatch_BlocklistedEmailOrDomain_Fails403Blocked_ForBothCandidateForms_AndWritesNoCandidateForIt()
    {
        await Jobs(ClientA).Upsert(OwnJob, Push());
        await Candidates(ClientA).Upsert("c-known", Person("known@elsewhere.org"));
        await Candidates(ClientA).Upsert("c-ok", Person("fine@example.com", "Fay", "Ito"));
        Block(SpamBlocklistEntryTypeConstants.Email, "known@elsewhere.org");
        Block(SpamBlocklistEntryTypeConstants.EmailDomain, "spam.test");

        var result = await Applications(ClientA).UpsertBatch(AppBatch(
            AppItem("a-1", "c-known"),
            AppItem("a-2", inline: Inline("c-new", "Bot@Spam.TEST")),
            AppItem("a-3", "c-ok"),
            AppItem("a-4", inline: Inline("c-fresh", "fresh@example.com"))));

        AssertFailed(result.Items[0], "blocked", 403);
        AssertFailed(result.Items[1], "blocked", 403);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[2].Status);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[3].Status);
        Assert.Equal(2, TicketCount());
        await Assert.ThrowsAsync<CodedNotFoundException>(() => Candidates(ClientA).Get("c-new"));   // nothing was written for the blocked inline candidate
        Assert.Equal(0, CandidateCount("bot@spam.test") + CandidateCount("Bot@Spam.TEST"));
    }

    [Fact]
    public async Task UpsertBatch_ABlockedItem_AgreesWithTheSingleRoute()
    {
        await Arrange(ClientA);
        Block(SpamBlocklistEntryTypeConstants.Email, "dana@example.com");

        var single = await Assert.ThrowsAsync<CodedForbiddenException>(() => Applications(ClientA).Upsert("a-1", Apply()));
        var batch = await Applications(ClientA).UpsertBatch(AppBatch(AppItem("a-1")));

        Assert.Equal(single.Code, batch.Items.Single().Error!.Code);
        Assert.Equal(1, batch.Failed);
        Assert.Equal(0, TicketCount());
    }

    [Fact]
    public async Task UpsertBatch_OneBadItemNeverFailsTheOthers_AndEachFailureHasTheSingleRoutesCode()
    {
        await Arrange(ClientA);
        await Candidates(ClientA).Upsert("c-2", Person("second@example.com", "Sam", "Ng"));
        var posting = SeedNativeJob(isPosted: true);

        var noCandidate = AppItem("a-2", candidate: null);
        var ownJobWithAnswers = AppItem("a-6", "c-1", answers: new Dictionary<Guid, string?> { [Guid.NewGuid()] = "x" });
        var result = await Applications(ClientA).UpsertBatch(AppBatch(
            AppItem("a-1", "c-1"),
            noCandidate,
            AppItem("a-3", "nope"),
            AppItem("bad id!", "c-2"),
            AppItem("a-5", "c-2", job: null, posting: posting.Id),
            ownJobWithAnswers,
            AppItem("", "c-2"),
            AppItem("a-7", "c-2")));

        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[0].Status);
        AssertFailed(result.Items[1], "validation_failed", 422);
        AssertFailed(result.Items[2], "candidate_not_found", 404);
        AssertFailed(result.Items[3], "validation_failed", 422);
        Assert.Equal("bad id!", result.Items[3].ExternalId);
        AssertFailed(result.Items[4], "postings_not_enabled", 403);
        AssertFailed(result.Items[5], "validation_failed", 422);
        AssertFailed(result.Items[6], "validation_failed", 422);
        Assert.Equal(string.Empty, result.Items[6].ExternalId);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[7].Status);
        Assert.Equal(2, result.Succeeded);
        Assert.Equal(6, result.Failed);
        Assert.Equal(2, TicketCount());
    }

    [Fact]
    public async Task UpsertBatch_UnknownAssignee_FailsOnlyItsItem_AndALinkedOneIsAssigned()
    {
        await Arrange(ClientA);
        await Candidates(ClientA).Upsert("c-2", Person("second@example.com", "Sam", "Ng"));
        var userId = SeedUser(ClientA, "rec-1");
        var linked = AppItem("a-1", "c-1");
        linked.ExternalAssigneeUserId = "rec-1";
        var ghost = AppItem("a-2", "c-2");
        ghost.ExternalAssigneeUserId = "nobody";

        var result = await Applications(ClientA).UpsertBatch(AppBatch(linked, ghost));

        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[0].Status);
        Assert.Equal(userId, TicketRow(result.Items[0].Application!.Id).AssignedToUserId);
        AssertFailed(result.Items[1], "user_not_found", 422);
        Assert.Equal(1, TicketCount());
    }

    [Fact]
    public async Task UpsertBatch_HeuristicsFlagTheTicketButNeverBlock_CountingTheEarlierItemsOfTheBatch_AndIpVelocityIsSkipped()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ApplicationIntegrityIpVelocityThreshold"] = "1",
            ["ApplicationIntegrityCrossJobDuplicateThreshold"] = "2",
        }).Build();
        await Candidates(ClientA).Upsert("c-1", Person());
        foreach (var job in new[] { "j1", "j2", "j3" })
            await Jobs(ClientA).Upsert(job, Push(title: job));

        var result = await Applications(ClientA, configuration).UpsertBatch(AppBatch(AppItem("a-j1", job: "j1"), AppItem("a-j2", job: "j2"), AppItem("a-j3", job: "j3")));

        Assert.Equal(3, result.Succeeded);
        Assert.Equal([false, false, true], result.Items.Select(x => TicketRow(x.Application!.Id).IntegrityFlagged).ToList());
        Assert.Equal(3, TicketCount());
    }

    // ---------- the envelope ----------

    [Fact]
    public async Task UpsertBatch_EmptyBatch_IsRejected()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => Applications(ClientA).UpsertBatch(new BatchUpsertIntegrationApplicationsModel { Items = [] }));
        await Assert.ThrowsAsync<RequestValidationException>(() => Applications(ClientA).UpsertBatch(new BatchUpsertIntegrationApplicationsModel { Items = null! }));
        Assert.Equal(0, TicketCount());
    }

    [Fact]
    public async Task UpsertBatch_MoreThan250Items_IsRejected_AndWritesNothing()
    {
        await Arrange(ClientA);
        var items = Enumerable.Range(0, BatchUpsertIntegrationApplicationsModel.MaxItems + 1).Select(i => AppItem($"bulk-{i}", inline: Inline($"c-{i}", $"p{i}@example.com"))).ToArray();

        await Assert.ThrowsAsync<RequestValidationException>(() => Applications(ClientA).UpsertBatch(AppBatch(items)));

        Assert.Equal(0, TicketCount());
        Assert.Equal(1, CandidateCount());   // only the arranged candidate
    }

    [Fact]
    public async Task UpsertBatch_ANullItem_IsRejected()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => Applications(ClientA).UpsertBatch(new BatchUpsertIntegrationApplicationsModel { Items = [null!] }));
    }

    [Fact]
    public async Task UpsertBatch_Exactly250Items_AreAllApplied()
    {
        await Jobs(ClientA).Upsert(OwnJob, Push());
        var items = Enumerable.Range(0, BatchUpsertIntegrationApplicationsModel.MaxItems).Select(i => AppItem($"bulk-{i}", inline: Inline($"c-{i}", $"p{i}@example.com"))).ToArray();

        var result = await Applications(ClientA).UpsertBatch(AppBatch(items));

        Assert.Equal(250, result.Succeeded);
        Assert.Equal(0, result.Failed);
        Assert.Equal(250, TicketCount());
        Assert.Equal(250, CandidateCount());
        Assert.Equal(items.Select(x => x.ExternalId), result.Items.Select(x => x.ExternalId));
    }

    [Fact]
    public async Task UpsertBatch_NoClientBound_Throws()
    {
        var service = GetService<IntegrationApplicationService>(
            new Nullref.HireHub.Services.Core.Features.IntegrationClient.Services.IntegrationClientContextService(),
            Candidates(ClientA),
            ApplicationViewBuilder(),
            GetService<Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services.ApplicationIntegrityService>(new ConfigurationBuilder().Build()),
            GetTicketService(),
            GetService<Nullref.HireHub.Services.Core.Features.Audit.Services.AuditService>(ContextFor(ClientA)),
            UserResolver(ClientA),
            null!);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpsertBatch(AppBatch(AppItem("a-1"))));
    }

    // ---------- second tenant ----------

    [Fact]
    public async Task ASecondTenantWithTheSameClientSlugAndIds_SeesNothingOfTheFirst()
    {
        await Arrange(ClientA);
        await Applications(ClientA).Upsert("a-1", Apply());
        var other = BuildOtherTenant();
        var userContext = new Nullref.HireHub.Infrastructure.UserContextModel { TenantId = other.TenantId };
        var configuration = new ServiceConfiguration(TenantDataContextType.Create(other.Options, other.TenantId), Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance, userContext);
        var context = new Nullref.HireHub.Services.Core.Features.IntegrationClient.Services.IntegrationClientContextService
        {
            ClientId = other.ClientId,
            Name = "Board A",
            Slug = "board-a",
            SourceLabel = "Board A",
            TokenId = Guid.NewGuid(),
        };
        var links = new IntegrationCareerSiteLinks(configuration, OpenAdminContext(), new ConfigurationBuilder().Build());
        // Get, List and an unknown Withdraw never reach the candidate, integrity or ticket services.
        var service = new IntegrationApplicationService(configuration, context, null!, new IntegrationApplicationViewBuilder(configuration, links), null!, null!, null!, new IntegrationUserResolver(configuration, context), null);

        await Assert.ThrowsAsync<CodedNotFoundException>(() => service.Get("a-1"));
        await Assert.ThrowsAsync<CodedNotFoundException>(() => service.Withdraw("a-1", new WithdrawIntegrationApplicationModel()));
        Assert.Empty((await service.List(new ListIntegrationApplicationsModel())).Items);
        Assert.Equal(1, TicketCount());
    }

    // ---------- withdraw batch (POST /applications:withdraw) ----------

    private static IntegrationApplicationWithdrawBatchModel WithdrawItems(params (string Id, string? Reason)[] items)
        => new() { Items = items.Select(x => new IntegrationApplicationWithdrawItemModel { ExternalId = x.Id, Reason = x.Reason }).ToList() };

    private int TransitionCount(Guid ticketId)
    {
        using var context = OpenTenantContext();
        return context.TicketStageTransition.Count(x => x.TicketId == ticketId);
    }

    [Fact]
    public async Task WithdrawBatch_MovesEachApplicationToTheWithdrawnStage_AndReportsUpdated()
    {
        await Arrange(ClientA);
        await Candidates(ClientA).Upsert("c-2", Person("sam@example.com", "Sam", "Ng"));
        var withdrawn = AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7);
        var one = await Applications(ClientA).Upsert("a-1", Apply("c-1"));
        var two = await Applications(ClientA).Upsert("a-2", Apply("c-2"));

        var result = await Applications(ClientA).WithdrawBatch(WithdrawItems(("a-1", " Accepted another offer "), ("a-2", null)));

        Assert.Equal(2, result.Succeeded);
        Assert.Equal(0, result.Failed);
        Assert.Equal(new[] { "a-1", "a-2" }, result.Items.Select(x => x.ExternalId).ToArray());
        Assert.All(result.Items, x =>
        {
            Assert.Equal(IntegrationBatchItemStatusConstants.Updated, x.Status);
            Assert.Null(x.Error);
            Assert.Equal(IntegrationApplicationStatusConstants.Withdrawn, x.Application!.Status);
            Assert.False(x.Application.Created);
        });
        Assert.Equal(one.Id, result.Items[0].Application!.Id);
        Assert.Equal(two.Id, result.Items[1].Application!.Id);
        Assert.Equal(withdrawn, TicketRow(one.Id).CurrentStageId);
        Assert.Equal(withdrawn, TicketRow(two.Id).CurrentStageId);
        using var context = OpenTenantContext();
        Assert.Contains(context.TicketStageTransition.Where(x => x.TicketId == one.Id), x => x.ToStageId == withdrawn && x.Note == "Accepted another offer");
    }

    [Fact]
    public async Task WithdrawBatch_AnAlreadyEndedApplication_IsIgnored_AndNothingIsWritten()
    {
        await Arrange(ClientA);
        AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7);
        var created = await Applications(ClientA).Upsert("a-1", Apply());
        await MoveToRejected(created.Id);
        var before = await Applications(ClientA).Get("a-1");
        var transitions = TransitionCount(created.Id);

        var result = await Applications(ClientA).WithdrawBatch(WithdrawItems(("a-1", "too late")));

        var item = Assert.Single(result.Items);
        Assert.Equal(IntegrationBatchItemStatusConstants.Ignored, item.Status);
        Assert.Equal(IntegrationApplicationStatusConstants.NotSelected, item.Application!.Status);
        Assert.Equal(before.UpdatedAt, item.Application.UpdatedAt);
        Assert.Equal(1, result.Succeeded);
        Assert.Equal(0, result.Failed);
        Assert.Equal(transitions, TransitionCount(created.Id));
    }

    [Fact]
    public async Task WithdrawBatch_AlreadyWithdrawnOnASecondCall_IsIgnored()
    {
        await Arrange(ClientA);
        AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7);
        var created = await Applications(ClientA).Upsert("a-1", Apply());

        var first = await Applications(ClientA).WithdrawBatch(WithdrawItems(("a-1", "one")));
        var second = await Applications(ClientA).WithdrawBatch(WithdrawItems(("a-1", "two")));

        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, first.Items.Single().Status);
        Assert.Equal(IntegrationBatchItemStatusConstants.Ignored, second.Items.Single().Status);
        Assert.Equal(first.Items.Single().Application!.UpdatedAt, second.Items.Single().Application!.UpdatedAt);
        using var context = OpenTenantContext();
        Assert.Equal(1, context.TicketStageTransition.Count(x => x.TicketId == created.Id && x.ToStageId == TicketRow(created.Id).CurrentStageId));
    }

    [Fact]
    public async Task WithdrawBatch_PipelineWithoutAWithdrawnStage_FailsTheItemWithNoWithdrawnStage()
    {
        await Arrange(ClientA);
        var created = await Applications(ClientA).Upsert("a-1", Apply());

        var result = await Applications(ClientA).WithdrawBatch(WithdrawItems(("a-1", null)));

        var item = Assert.Single(result.Items);
        Assert.Equal(IntegrationBatchItemStatusConstants.Failed, item.Status);
        Assert.Equal("no_withdrawn_stage", item.Error!.Code);
        Assert.Equal(422, item.Error.Status);
        Assert.Null(item.Application);
        Assert.Equal(0, result.Succeeded);
        Assert.Equal(1, result.Failed);
        Assert.Equal(StageOf("New"), TicketRow(created.Id).CurrentStageId);
    }

    [Fact]
    public async Task WithdrawBatch_UnknownAndAnotherClientsApplications_FailWithApplicationNotFound_AndTheRestStillApply()
    {
        await Arrange(ClientA);
        await Candidates(ClientA).Upsert("c-2", Person("sam@example.com", "Sam", "Ng"));
        var withdrawn = AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7);
        var mine = await Applications(ClientA).Upsert("a-1", Apply("c-1"));
        var other = await Applications(ClientA).Upsert("a-2", Apply("c-2"));

        var result = await Applications(ClientB).WithdrawBatch(WithdrawItems(("a-1", null), ("nope", null)));
        var mixed = await Applications(ClientA).WithdrawBatch(WithdrawItems(("nope", null), ("a-1", null)));

        Assert.All(result.Items, x =>
        {
            Assert.Equal(IntegrationBatchItemStatusConstants.Failed, x.Status);
            Assert.Equal("application_not_found", x.Error!.Code);
            Assert.Equal(404, x.Error.Status);
        });
        Assert.Equal(2, result.Failed);
        Assert.Equal(new[] { IntegrationBatchItemStatusConstants.Failed, IntegrationBatchItemStatusConstants.Updated }, mixed.Items.Select(x => x.Status).ToArray());
        Assert.Equal(withdrawn, TicketRow(mine.Id).CurrentStageId);
        Assert.Equal(StageOf("New"), TicketRow(other.Id).CurrentStageId);
    }

    [Fact]
    public async Task WithdrawBatch_TheSameIdTwice_FailsTheSecondItemWithDuplicateInBatch()
    {
        await Arrange(ClientA);
        AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7);
        var created = await Applications(ClientA).Upsert("a-1", Apply());

        var result = await Applications(ClientA).WithdrawBatch(WithdrawItems(("a-1", "first"), ("a-1", "second")));

        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, result.Items[0].Status);
        Assert.Equal(IntegrationBatchItemStatusConstants.Failed, result.Items[1].Status);
        Assert.Equal("duplicate_in_batch", result.Items[1].Error!.Code);
        Assert.Equal(422, result.Items[1].Error!.Status);
        Assert.Equal(1, result.Succeeded);
        Assert.Equal(1, result.Failed);
        using var context = OpenTenantContext();
        var withdrawnStage = TicketRow(created.Id).CurrentStageId;
        Assert.Equal(1, context.TicketStageTransition.Count(x => x.TicketId == created.Id && x.ToStageId == withdrawnStage));
    }

    [Fact]
    public async Task WithdrawBatch_AnInvalidItem_FailsWithValidationFailed_WithoutStoppingTheRest()
    {
        await Arrange(ClientA);
        AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7);
        var created = await Applications(ClientA).Upsert("a-1", Apply());

        var result = await Applications(ClientA).WithdrawBatch(WithdrawItems(
            ("a-1", new string('x', WithdrawIntegrationApplicationModel.ReasonMaxLength + 1)),
            ("bad id!", null),
            ("", null),
            ("a-1", "fine")));

        Assert.All(result.Items, x => Assert.Equal(IntegrationBatchItemStatusConstants.Failed, x.Status));
        Assert.All(result.Items.Take(3), x =>
        {
            Assert.Equal("validation_failed", x.Error!.Code);
            Assert.Equal(422, x.Error.Status);
        });
        // The fourth item repeats the id of the first: the in-batch duplicate rule fires before the item's own validation, so the id is spent.
        Assert.Equal("duplicate_in_batch", result.Items[3].Error!.Code);
        Assert.Equal(StageOf("New"), TicketRow(created.Id).CurrentStageId);
    }

    [Fact]
    public async Task WithdrawBatch_Envelope_NeedsOneToMaxItems()
    {
        await Arrange(ClientA);
        AddStage("Withdrawn", StageKindConstants.Withdrawn, StageMilestoneConstants.Archived, 7);
        var created = await Applications(ClientA).Upsert("a-1", Apply());

        await Assert.ThrowsAsync<RequestValidationException>(() => Applications(ClientA).WithdrawBatch(new IntegrationApplicationWithdrawBatchModel()));
        await Assert.ThrowsAsync<RequestValidationException>(() => Applications(ClientA).WithdrawBatch(
            WithdrawItems(Enumerable.Range(0, IntegrationApplicationWithdrawBatchModel.MaxItems + 1).Select(i => ($"x-{i}", (string?)null)).ToArray())));

        Assert.Equal(StageOf("New"), TicketRow(created.Id).CurrentStageId);
        var maxed = await Applications(ClientA).WithdrawBatch(
            WithdrawItems(Enumerable.Range(0, IntegrationApplicationWithdrawBatchModel.MaxItems).Select(i => ($"x-{i}", (string?)null)).ToArray()));
        Assert.Equal(IntegrationApplicationWithdrawBatchModel.MaxItems, maxed.Failed);
    }
}
