using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Application.Utilities;
using Nullref.HireHub.Services.Core.Features.Audit.Utilities;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Integration.Services;

/// <summary>Chunk 46d: /candidates (INTEGRATION-API-SPEC.md 6.4) with two clients and two tenants.</summary>
public class IntegrationCandidateServiceTests : IntegrationServiceTestBase
{
    private static UpsertIntegrationCandidateModel Body(string email = "dana@example.com", string first = "Dana", string last = "Reyes",
        string? phone = "+15125550100", DateTime? sourceUpdatedAt = null)
        => new() { FirstName = first, LastName = last, Email = email, Phone = phone, SourceUpdatedAt = sourceUpdatedAt };

    private TenantEntity.Candidate Row(Guid candidateId)
    {
        using var context = OpenTenantContext();
        return context.Candidate.AsNoTracking().Single(x => x.Id == candidateId);
    }

    private int CandidateCount()
    {
        using var context = OpenTenantContext();
        return context.Candidate.Count();
    }

    private Guid SeedCandidate(string email, string first = "Existing", string last = "Person", string? phone = null, string? source = null)
    {
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate { FirstName = first, LastName = last, Email = email, Phone = phone, Source = source };
        context.Candidate.Add(candidate);
        context.SaveChanges();
        return candidate.Id;
    }

    // ---------- create / match ----------

    [Fact]
    public async Task Upsert_NewExternalId_CreatesCandidateWithClientSourceAndReference()
    {
        var recorder = new RecordingTrigger();
        var result = await Candidates(ClientA, recorder).Upsert("c-1", Body());

        Assert.True(result.Created);
        Assert.False(result.MatchedExisting);
        Assert.True(result.Applied);
        Assert.False(result.HasResume);
        Assert.Equal("c-1", result.ExternalId);

        var row = Row(result.CandidateId);
        Assert.Equal("Dana", row.FirstName);
        Assert.Equal("dana@example.com", row.Email);
        Assert.Equal("Board A", row.Source);

        using var context = OpenTenantContext();
        var reference = Assert.Single(context.ExternalReference);
        Assert.Equal(ClientA, reference.IntegrationClientId);
        Assert.Equal(ExternalEntityTypeConstants.Candidate, reference.EntityType);
        Assert.Equal(row.Id, reference.LocalId);
        Assert.Single(context.CandidateSourceHistory.Where(x => x.CandidateId == row.Id));
    }

    [Fact]
    public async Task Upsert_NeverFiresAnAutomationTrigger()
    {
        var recorder = new RecordingTrigger();
        var service = Candidates(ClientA, recorder);

        await service.Upsert("c-1", Body());
        await service.Upsert("c-1", Body(first: "Changed"));
        SeedCandidate("match@example.com");
        await service.Upsert("c-2", Body(email: "match@example.com"));

        Assert.Empty(recorder.Calls);
    }

    [Fact]
    public async Task Upsert_MatchesExistingCandidateByNormalisedEmail_AndKeepsItsSource()
    {
        var existing = SeedCandidate("Dana@Example.com", source: "Referral");

        var result = await Candidates(ClientA).Upsert("c-1", Body(email: "  dana@EXAMPLE.com "));

        Assert.True(result.MatchedExisting);
        Assert.True(result.Created);
        Assert.Equal(existing, result.CandidateId);
        Assert.Equal(1, CandidateCount());
        Assert.Equal("Referral", Row(existing).Source);
        Assert.Equal("Dana", Row(existing).FirstName);   // last write wins, even on the linking call
    }

    [Fact]
    public async Task Upsert_TwoClientsSameEmail_ShareOneCandidate_EachWithItsOwnReference()
    {
        var a = await Candidates(ClientA).Upsert("a-1", Body());
        var b = await Candidates(ClientB).Upsert("b-77", Body(email: "DANA@example.com", first: "D."));

        Assert.Equal(a.CandidateId, b.CandidateId);
        Assert.True(b.MatchedExisting);
        Assert.Equal(1, CandidateCount());
        Assert.Equal("Board A", Row(a.CandidateId).Source);   // the first client that created the person keeps the source
        using var context = OpenTenantContext();
        Assert.Equal(2, context.ExternalReference.Count());
    }

    [Fact]
    public async Task Upsert_SameNameDifferentEmail_NeverMerges()
    {
        SeedCandidate("someone.else@example.com", first: "Dana", last: "Reyes", phone: "+15125550100");

        var result = await Candidates(ClientA).Upsert("c-1", Body());

        Assert.False(result.MatchedExisting);
        Assert.Equal(2, CandidateCount());
    }

    [Fact]
    public async Task Upsert_SeveralCandidatesShareTheEmail_LinksTheOldestOne()
    {
        var oldest = SeedCandidate("dup@example.com", first: "Old");
        await Task.Delay(5);
        SeedCandidate("dup@example.com", first: "New");

        var result = await Candidates(ClientA).Upsert("c-1", Body(email: "dup@example.com"));

        Assert.Equal(oldest, result.CandidateId);
    }

    // ---------- update / replay / ordering ----------

    [Fact]
    public async Task Upsert_ExistingReference_UpdatesInPlaceWithoutCreating()
    {
        var service = Candidates(ClientA);
        var first = await service.Upsert("c-1", Body());
        var second = await service.Upsert("c-1", Body(first: "Danielle", last: "Reyes-Smith", phone: "+15125550199"));

        Assert.False(second.Created);
        Assert.False(second.MatchedExisting);
        Assert.True(second.Applied);
        Assert.Equal(first.CandidateId, second.CandidateId);
        Assert.Equal(1, CandidateCount());
        var row = Row(first.CandidateId);
        Assert.Equal("Danielle", row.FirstName);
        Assert.Equal("Reyes-Smith", row.LastName);
        Assert.Equal("+15125550199", row.Phone);
        Assert.Equal("Danielle", second.FirstName);
    }

    [Fact]
    public async Task Upsert_IdenticalReplay_ChangesNothingAndWritesNoExtraAuditEntry()
    {
        var service = Candidates(ClientA);
        var first = await service.Upsert("c-1", Body());
        var auditBefore = AuditCount();

        var replay = await service.Upsert("c-1", Body());

        Assert.False(replay.Created);
        Assert.Equal(first.UpdatedAt, replay.UpdatedAt);
        Assert.Equal(auditBefore, AuditCount());
        Assert.Equal(1, CandidateCount());
    }

    [Fact]
    public async Task Upsert_LastWriteWinsAcrossClients()
    {
        var a = await Candidates(ClientA).Upsert("a-1", Body(first: "FromA"));
        await Candidates(ClientB).Upsert("b-1", Body(first: "FromB"));
        Assert.Equal("FromB", Row(a.CandidateId).FirstName);

        await Candidates(ClientA).Upsert("a-1", Body(first: "FromA-again"));
        Assert.Equal("FromA-again", Row(a.CandidateId).FirstName);
    }

    [Fact]
    public async Task Upsert_OmittedPhone_DoesNotClearTheNumberHireHubHolds()
    {
        var service = Candidates(ClientA);
        var first = await service.Upsert("c-1", Body(phone: "+15125550100"));

        var second = await service.Upsert("c-1", Body(phone: null));

        Assert.Equal("+15125550100", Row(first.CandidateId).Phone);
        Assert.Null(second.Phone);   // this client's own view records what it sent
    }

    [Fact]
    public async Task Upsert_StaleSourceUpdatedAt_IsIgnoredWithAppliedFalse()
    {
        var service = Candidates(ClientA);
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        var first = await service.Upsert("c-1", Body(first: "Newer", sourceUpdatedAt: t));

        var stale = await service.Upsert("c-1", Body(first: "Older", sourceUpdatedAt: t.AddHours(-1)));

        Assert.False(stale.Applied);
        Assert.False(stale.Created);
        Assert.Equal("Newer", stale.FirstName);
        Assert.Equal("Newer", Row(first.CandidateId).FirstName);
    }

    [Fact]
    public async Task Upsert_EqualOrNewerOrMissingSourceUpdatedAt_Applies()
    {
        var service = Candidates(ClientA);
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        var first = await service.Upsert("c-1", Body(first: "One", sourceUpdatedAt: t));

        Assert.True((await service.Upsert("c-1", Body(first: "Two", sourceUpdatedAt: t))).Applied);
        Assert.True((await service.Upsert("c-1", Body(first: "Three", sourceUpdatedAt: t.AddMinutes(1)))).Applied);
        Assert.True((await service.Upsert("c-1", Body(first: "Four", sourceUpdatedAt: null))).Applied);
        Assert.Equal("Four", Row(first.CandidateId).FirstName);

        // Omitting sourceUpdatedAt keeps the stored one: an old payload is still refused afterwards.
        Assert.False((await service.Upsert("c-1", Body(first: "Old", sourceUpdatedAt: t))).Applied);
    }

    [Fact]
    public async Task Upsert_ExternalIdIsCaseSensitive()
    {
        var service = Candidates(ClientA);
        var lower = await service.Upsert("abc", Body(email: "one@example.com"));
        var upper = await service.Upsert("ABC", Body(email: "two@example.com"));

        Assert.NotEqual(lower.CandidateId, upper.CandidateId);
        Assert.Equal(2, CandidateCount());
    }

    // ---------- email change ----------

    [Fact]
    public async Task Upsert_EmailChange_IsAllowedWhenNoOtherCandidateHasIt()
    {
        var service = Candidates(ClientA);
        var first = await service.Upsert("c-1", Body());

        var second = await service.Upsert("c-1", Body(email: "new.address@example.com"));

        Assert.Equal("new.address@example.com", Row(first.CandidateId).Email);
        Assert.Equal("new.address@example.com", second.Email);
    }

    [Fact]
    public async Task Upsert_EmailChange_ToAnotherCandidatesEmail_Is409AndChangesNothing()
    {
        var service = Candidates(ClientA);
        var first = await service.Upsert("c-1", Body());
        SeedCandidate("taken@example.com");

        var ex = await Assert.ThrowsAsync<ConflictException>(() => service.Upsert("c-1", Body(email: "TAKEN@example.com", first: "Renamed")));

        Assert.Equal("email_belongs_to_another_candidate", ex.Code);
        var row = Row(first.CandidateId);
        Assert.Equal("dana@example.com", row.Email);
        Assert.Equal("Dana", row.FirstName);   // nothing at all was changed
        Assert.Equal("Dana", (await service.Get("c-1")).FirstName);
    }

    [Fact]
    public async Task Upsert_EmailChangeOnlyInCase_IsNotAConflict()
    {
        var service = Candidates(ClientA);
        await service.Upsert("c-1", Body());

        var result = await service.Upsert("c-1", Body(email: "Dana@Example.com"));

        Assert.True(result.Applied);
    }

    // ---------- validation ----------

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("has/slash")]
    [InlineData("café")]
    public async Task Upsert_InvalidExternalId_Is422(string externalId)
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => Candidates(ClientA).Upsert(externalId, Body()));
    }

    [Fact]
    public async Task Upsert_ExternalIdOver100Characters_Is422()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => Candidates(ClientA).Upsert(new string('a', 101), Body()));
        await Candidates(ClientA).Upsert(new string('a', 100), Body());
    }

    [Theory]
    [InlineData("", "Reyes", "dana@example.com")]
    [InlineData("Dana", " ", "dana@example.com")]
    [InlineData("Dana", "Reyes", "")]
    [InlineData("Dana", "Reyes", "not-an-email")]
    public async Task Upsert_MissingOrInvalidRequiredFields_Is422(string first, string last, string email)
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => Candidates(ClientA).Upsert("c-1", Body(email: email, first: first, last: last)));
        Assert.Equal(0, CandidateCount());
    }

    [Fact]
    public async Task Upsert_FieldsOverTheirLimits_Are422()
    {
        var service = Candidates(ClientA);
        await Assert.ThrowsAsync<RequestValidationException>(() => service.Upsert("c-1", Body(first: new string('x', 101))));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.Upsert("c-1", Body(last: new string('x', 101))));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.Upsert("c-1", Body(phone: new string('1', 41))));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.Upsert("c-1", Body(email: new string('x', 296) + "@a.io")));
    }

    [Fact]
    public async Task Upsert_WithoutABoundClient_Throws()
    {
        var unbound = GetService<IntegrationCandidateService>(new Nullref.HireHub.Services.Core.Features.IntegrationClient.Services.IntegrationClientContextService(),
            GetService<Nullref.HireHub.Services.Core.Features.Candidate.Services.CandidateService>(
                GetService<Nullref.HireHub.Services.Core.Features.Audit.Services.AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), new RecordingTrigger()),
            new FakeResumeStorageService(), ApplicationViewBuilder(), GetService<Nullref.HireHub.Services.Core.Features.Audit.Services.AuditService>());

        await Assert.ThrowsAsync<InvalidOperationException>(() => unbound.Upsert("c-1", Body()));
    }

    // ---------- get / isolation ----------

    [Fact]
    public async Task Get_ReturnsWhatThisClientSent_NotTheSharedRow()
    {
        await Candidates(ClientA).Upsert("a-1", Body(first: "FromA", phone: "+1-A"));
        await Candidates(ClientB).Upsert("b-1", Body(first: "FromB", phone: "+1-B"));

        var seenByA = await Candidates(ClientA).Get("a-1");
        var seenByB = await Candidates(ClientB).Get("b-1");

        Assert.Equal("FromA", seenByA.FirstName);
        Assert.Equal("+1-A", seenByA.Phone);
        Assert.Equal("FromB", seenByB.FirstName);
        Assert.Equal("+1-B", seenByB.Phone);
        Assert.Equal(seenByA.CandidateId, seenByB.CandidateId);
        Assert.False(seenByA.MatchedExisting);
        Assert.True(seenByA.Applied);
        Assert.False(seenByA.Created);
    }

    [Fact]
    public async Task Get_UnknownId_And_AnotherClientsId_Are404CandidateNotFound_Identically()
    {
        await Candidates(ClientA).Upsert("a-only", Body());

        var unknown = await Assert.ThrowsAsync<CodedNotFoundException>(() => Candidates(ClientB).Get("nope"));
        var foreign = await Assert.ThrowsAsync<CodedNotFoundException>(() => Candidates(ClientB).Get("a-only"));

        Assert.Equal("candidate_not_found", unknown.Code);
        Assert.Equal(unknown.Code, foreign.Code);
        Assert.Equal(unknown.Message, foreign.Message);
    }

    [Fact]
    public async Task ClientB_CannotUploadResumeToOrDeleteClientAsCandidate()
    {
        await Candidates(ClientA).Upsert("a-only", Body());

        await Assert.ThrowsAsync<CodedNotFoundException>(() => Candidates(ClientB).UploadResume("a-only", Pdf()));
        await Assert.ThrowsAsync<CodedNotFoundException>(() => Candidates(ClientB).Delete("a-only"));

        Assert.Equal("a-only", (await Candidates(ClientA).Get("a-only")).ExternalId);
        Assert.Null(Row((await Candidates(ClientA).Get("a-only")).CandidateId).ResumeUrl);
    }

    [Fact]
    public async Task SameExternalIdUnderTwoClients_AreTwoIndependentReferences()
    {
        await Candidates(ClientA).Upsert("4821", Body(email: "one@example.com", first: "One"));
        await Candidates(ClientB).Upsert("4821", Body(email: "two@example.com", first: "Two"));

        Assert.Equal("One", (await Candidates(ClientA).Get("4821")).FirstName);
        Assert.Equal("Two", (await Candidates(ClientB).Get("4821")).FirstName);
    }

    [Fact]
    public async Task OtherTenant_SameClientSlugAndExternalId_AreCompletelySeparate()
    {
        await Candidates(ClientA).Upsert("c-1", Body());

        var other = BuildOtherTenantCandidates();
        await Assert.ThrowsAsync<CodedNotFoundException>(() => other.Get("c-1"));

        var created = await other.Upsert("c-1", Body(first: "OtherTenant"));
        Assert.True(created.Created);
        Assert.False(created.MatchedExisting);   // same email, but a different tenant's candidate table
        Assert.Equal("Dana", (await Candidates(ClientA).Get("c-1")).FirstName);
        Assert.Equal(1, CandidateCount());
    }

    private IntegrationCandidateService BuildOtherTenantCandidates()
    {
        var other = BuildOtherTenant();
        var userContext = new Nullref.HireHub.Infrastructure.UserContextModel { TenantId = other.TenantId };
        var configuration = new ServiceConfiguration(TenantDataContextType.Create(other.Options, other.TenantId), Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance, userContext);
        var context = new Nullref.HireHub.Services.Core.Features.IntegrationClient.Services.IntegrationClientContextService
        {
            ClientId = other.ClientId, Name = "Board A", Slug = "board-a", SourceLabel = "Board A", TokenId = Guid.NewGuid(),
        };
        var storage = new FakeResumeStorageService();
        var audit = new Nullref.HireHub.Services.Core.Features.Audit.Services.AuditService(configuration, context);
        var candidateService = new Nullref.HireHub.Services.Core.Features.Candidate.Services.CandidateService(
            configuration, audit, storage, new FakeResumeParsingService(null), GetJobAuthorizationService(), new RecordingTrigger());
        var links = new IntegrationCareerSiteLinks(configuration, OpenAdminContext(), new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        return new IntegrationCandidateService(configuration, context, candidateService, storage, new IntegrationApplicationViewBuilder(configuration, links), audit);
    }

    // ---------- delete ----------

    [Fact]
    public async Task Delete_RemovesOnlyThisClientsReference_KeepsCandidateAndOtherClientsLink()
    {
        var a = await Candidates(ClientA).Upsert("a-1", Body());
        await Candidates(ClientB).Upsert("b-1", Body());

        await Candidates(ClientA).Delete("a-1");

        await Assert.ThrowsAsync<CodedNotFoundException>(() => Candidates(ClientA).Get("a-1"));
        Assert.Equal("b-1", (await Candidates(ClientB).Get("b-1")).ExternalId);
        Assert.Equal(1, CandidateCount());
        Assert.Equal(a.CandidateId, Row(a.CandidateId).Id);
        using var context = OpenTenantContext();
        Assert.Equal(ClientB, Assert.Single(context.ExternalReference).IntegrationClientId);
    }

    [Fact]
    public async Task Delete_WritesAnAuditEntryUnderTheTokenAndClient_AndASecondDeleteIs404()
    {
        var a = await Candidates(ClientA).Upsert("a-1", Body());
        using (var before = OpenTenantContext())
        {
            var referenceId = before.ExternalReference.Single().Id;
            await Candidates(ClientA).Delete("a-1");

            var entry = before.AuditEntry.AsNoTracking().Single(x => x.SubjectType == AuditSubjectTypeConstants.ExternalReference && x.Action == AuditActionConstants.Delete);
            Assert.Equal(referenceId, entry.SubjectId);
            Assert.Equal(TokenA, entry.ActorApiTokenId);
            Assert.Equal(ClientA, entry.ActorIntegrationClientId);
            Assert.Null(entry.ActorUserId);
        }

        await Assert.ThrowsAsync<CodedNotFoundException>(() => Candidates(ClientA).Delete("a-1"));
        Assert.NotNull(Row(a.CandidateId));
    }

    [Fact]
    public async Task Delete_ThenUpsert_RelinksToTheSameCandidateByEmail()
    {
        var service = Candidates(ClientA);
        var first = await service.Upsert("c-1", Body());
        await service.Delete("c-1");

        var again = await service.Upsert("c-1", Body());

        Assert.True(again.Created);
        Assert.True(again.MatchedExisting);
        Assert.Equal(first.CandidateId, again.CandidateId);
    }

    // ---------- audit ----------

    [Fact]
    public async Task Writes_AreAuditedWithTheMachineActor_AndEachHashCoversThem()
    {
        var service = Candidates(ClientA);
        var first = await service.Upsert("c-1", Body());
        await service.Upsert("c-1", Body(first: "Changed"));
        await service.UploadResume("c-1", Pdf());

        using var context = OpenTenantContext();
        var entries = context.AuditEntry.AsNoTracking().OrderBy(x => x.SequenceNumber).ToList();
        Assert.True(entries.Count >= 4);
        Assert.All(entries, e =>
        {
            Assert.Equal(TokenA, e.ActorApiTokenId);
            Assert.Equal(ClientA, e.ActorIntegrationClientId);
            Assert.Null(e.ActorUserId);
        });
        Assert.Contains(entries, e => e.SubjectType == AuditSubjectTypeConstants.Candidate && e.SubjectId == first.CandidateId && e.Action == AuditActionConstants.Create);
        Assert.Contains(entries, e => e.SubjectType == AuditSubjectTypeConstants.ExternalReference && e.Action == AuditActionConstants.Create);
        // Every entry's hash covers its actor columns. (The chain LINK cannot be asserted here: the InMemory provider gives every
        // row sequence number 0; AuditEntryHasherTests verifies whole chains.)
        Assert.All(entries, e => Assert.True(AuditEntryHasher.Verifies(e)));
    }

    private int AuditCount()
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Count();
    }

    // ---------- resume ----------

    private static UploadIntegrationCandidateResumeModel Pdf(string name = "resume.pdf", int size = 2048, string contentType = "application/pdf")
        => new() { FileBytes = new byte[size], FileName = name, ContentType = contentType };

    [Theory]
    [InlineData("resume.pdf", "application/pdf")]
    [InlineData("resume.DOC", "application/msword")]
    [InlineData("resume.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    public async Task UploadResume_AcceptsPdfDocAndDocx(string name, string contentType)
    {
        var storage = new FakeResumeStorageService();
        var service = Candidates(ClientA, storage: storage);
        var first = await service.Upsert("c-1", Body());

        var result = await service.UploadResume("c-1", Pdf(name, contentType: contentType));

        Assert.True(result.HasResume);
        Assert.Equal(name, result.ResumeFileName);
        var row = Row(first.CandidateId);
        Assert.Equal(name, row.ResumeFileName);
        Assert.NotNull(row.ResumeUrl);
        Assert.NotNull(await storage.Read(row.ResumeUrl!));
        Assert.True((await service.Get("c-1")).HasResume);
    }

    [Fact]
    public async Task UploadResume_LatestUploadWins()
    {
        var service = Candidates(ClientA);
        var first = await service.Upsert("c-1", Body());
        await service.UploadResume("c-1", Pdf("first.pdf"));
        var firstKey = Row(first.CandidateId).ResumeUrl;

        await service.UploadResume("c-1", Pdf("second.pdf"));

        Assert.Equal("second.pdf", Row(first.CandidateId).ResumeFileName);
        Assert.NotEqual(firstKey, Row(first.CandidateId).ResumeUrl);
        Assert.Equal("second.pdf", (await service.Get("c-1")).ResumeFileName);
    }

    [Theory]
    [InlineData("resume.exe", "application/pdf")]
    [InlineData("resume.pdf", "text/plain")]
    [InlineData("resume.pdf", "application/msword")]     // extension and content type disagree
    [InlineData("resume", "application/pdf")]
    [InlineData("resume.pdf", null)]
    public async Task UploadResume_WrongTypeOrMismatch_Is422_AndStoresNothing(string name, string? contentType)
    {
        var storage = new FakeResumeStorageService();
        var service = Candidates(ClientA, storage: storage);
        var first = await service.Upsert("c-1", Body());

        await Assert.ThrowsAsync<RequestValidationException>(() => service.UploadResume("c-1", Pdf(name, contentType: contentType!)));

        Assert.Null(Row(first.CandidateId).ResumeUrl);
        Assert.False((await service.Get("c-1")).HasResume);
    }

    [Fact]
    public async Task UploadResume_EmptyFile_And_OverTenMegabytes_Are422_ExactlyTenMegabytesIsAccepted()
    {
        var service = Candidates(ClientA);
        await service.Upsert("c-1", Body());

        await Assert.ThrowsAsync<RequestValidationException>(() => service.UploadResume("c-1", Pdf(size: 0)));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.UploadResume("c-1", Pdf(size: (int)ResumeUploadConstraints.MaxBytes + 1)));
        Assert.True((await service.UploadResume("c-1", Pdf(size: (int)ResumeUploadConstraints.MaxBytes))).HasResume);
    }

    [Fact]
    public async Task UploadResume_KeepsOnlyTheBaseFileName()
    {
        var service = Candidates(ClientA);
        await service.Upsert("c-1", Body());

        var result = await service.UploadResume("c-1", Pdf("..\\..\\etc/passwd\\evil\u0007.pdf"));

        Assert.Equal("evil.pdf", result.ResumeFileName);
    }

    [Fact]
    public async Task UploadResume_UnknownCandidate_Is404()
    {
        await Assert.ThrowsAsync<CodedNotFoundException>(() => Candidates(ClientA).UploadResume("missing", Pdf()));
    }

    // ---------- batches: shared arrangement ----------

    private static BatchIntegrationCandidateItemModel Item(string externalId, string email = "dana@example.com", string first = "Dana", string last = "Reyes",
        string? phone = "+15125550100", DateTime? sourceUpdatedAt = null)
        => new() { ExternalId = externalId, FirstName = first, LastName = last, Email = email, Phone = phone, SourceUpdatedAt = sourceUpdatedAt };

    private static BatchUpsertIntegrationCandidatesModel Batch(params BatchIntegrationCandidateItemModel[] items) => new() { Items = items.ToList() };

    private static IntegrationCandidateActionBatchModel Unlink(params string[] externalIds)
        => new() { Items = externalIds.Select(x => new IntegrationCandidateActionItemModel { ExternalId = x }).ToList() };

    private static UploadIntegrationCandidateResumeItemModel ResumeItem(string externalId, string name = "resume.pdf", int size = 2048, string? contentType = "application/pdf")
        => new() { ExternalId = externalId, FileBytes = new byte[size], FileName = name, ContentType = contentType };

    private static UploadIntegrationCandidateResumesModel Resumes(params UploadIntegrationCandidateResumeItemModel[] items) => new() { Items = items.ToList() };

    private List<TenantEntity.AuditEntry> AuditEntries()
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.AsNoTracking().ToList();
    }

    // ---------- upsert batch ----------

    [Fact]
    public async Task UpsertBatch_NewCandidates_AreCreatedInOrder_WithSourceReferenceAndHistory_AndNoAutomation()
    {
        var recorder = new RecordingTrigger();

        var result = await Candidates(ClientA, recorder).UpsertBatch(Batch(
            Item("c-1", "one@example.com", first: "One"),
            Item("c-2", "two@example.com", first: "Two"),
            Item("c-3", "three@example.com", first: "Three")));

        Assert.Equal(3, result.Items.Count);
        Assert.Equal(3, result.Succeeded);
        Assert.Equal(0, result.Failed);
        Assert.Equal(new[] { "c-1", "c-2", "c-3" }, result.Items.Select(x => x.ExternalId));
        Assert.All(result.Items, x =>
        {
            Assert.Equal(IntegrationBatchItemStatusConstants.Created, x.Status);
            Assert.Null(x.Error);
            Assert.True(x.Candidate!.Created);
            Assert.False(x.Candidate.MatchedExisting);
            Assert.True(x.Candidate.Applied);
            Assert.Equal(x.ExternalId, x.Candidate.ExternalId);
        });
        Assert.Equal("Two", result.Items[1].Candidate!.FirstName);

        Assert.Equal(3, CandidateCount());
        var row = Row(result.Items[0].Candidate!.CandidateId);
        Assert.Equal("One", row.FirstName);
        Assert.Equal("Board A", row.Source);
        using var context = OpenTenantContext();
        Assert.Equal(3, context.ExternalReference.Count(x => x.IntegrationClientId == ClientA && x.EntityType == ExternalEntityTypeConstants.Candidate));
        Assert.Equal(3, context.CandidateSourceHistory.Count(x => x.Source == "Board A" && x.ValidTo == null));
        Assert.Empty(recorder.Calls);

        // What the batch wrote is what GET reads back, and the single upsert sees the same rows (an identical replay changes nothing).
        Assert.Equal("Three", (await Candidates(ClientA).Get("c-3")).FirstName);
        Assert.False((await Candidates(ClientA).Upsert("c-1", Body("one@example.com", first: "One"))).Created);
    }

    [Fact]
    public async Task UpsertBatch_MatchesExistingCandidatesByNormalisedEmail_OldestFirst_AndKeepsTheirSource()
    {
        var existing = SeedCandidate("Dana@Example.com", source: "Referral");
        var oldest = SeedCandidate("dup@example.com", first: "Old");
        await Task.Delay(5);
        SeedCandidate("dup@example.com", first: "New");

        var result = await Candidates(ClientA).UpsertBatch(Batch(
            Item("c-1", "  dana@EXAMPLE.com "),
            Item("c-2", "dup@example.com", first: "Linked")));

        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[0].Status);
        Assert.True(result.Items[0].Candidate!.MatchedExisting);
        Assert.Equal(existing, result.Items[0].Candidate!.CandidateId);
        Assert.Equal(oldest, result.Items[1].Candidate!.CandidateId);
        Assert.Equal(3, CandidateCount());
        Assert.Equal("Referral", Row(existing).Source);
        Assert.Equal("Dana", Row(existing).FirstName);   // last write wins, even on the linking call
        Assert.Equal("Linked", Row(oldest).FirstName);
    }

    [Fact]
    public async Task UpsertBatch_TwoItemsWithTheSameNewEmail_ShareOneCandidate_LikeTwoSingleUpserts()
    {
        var result = await Candidates(ClientA).UpsertBatch(Batch(
            Item("c-1", "same@example.com", first: "First"),
            Item("c-2", "SAME@example.com", first: "Second")));

        Assert.True(result.Items[1].Candidate!.MatchedExisting);
        Assert.Equal(result.Items[0].Candidate!.CandidateId, result.Items[1].Candidate!.CandidateId);
        Assert.Equal(1, CandidateCount());
        Assert.Equal("Second", Row(result.Items[0].Candidate!.CandidateId).FirstName);
    }

    [Fact]
    public async Task UpsertBatch_TwoClientsSameEmail_ShareOneCandidate_EachWithItsOwnReference_AndItsOwnView()
    {
        var a = await Candidates(ClientA).UpsertBatch(Batch(Item("a-1", first: "FromA", phone: "+1-A")));
        var b = await Candidates(ClientB).UpsertBatch(Batch(Item("b-77", "DANA@example.com", first: "FromB", phone: "+1-B")));

        Assert.True(b.Items[0].Candidate!.MatchedExisting);
        Assert.Equal(a.Items[0].Candidate!.CandidateId, b.Items[0].Candidate!.CandidateId);
        Assert.Equal(1, CandidateCount());
        Assert.Equal("Board A", Row(a.Items[0].Candidate!.CandidateId).Source);
        Assert.Equal("FromA", (await Candidates(ClientA).Get("a-1")).FirstName);
        Assert.Equal("+1-B", (await Candidates(ClientB).Get("b-77")).Phone);
    }

    [Fact]
    public async Task UpsertBatch_ExistingReference_IsUpdated_PhoneOmittedDoesNotClearTheHireHubNumber()
    {
        var service = Candidates(ClientA);
        var first = await service.UpsertBatch(Batch(Item("c-1", phone: "+15125550100")));

        var second = await service.UpsertBatch(Batch(Item("c-1", first: "Danielle", last: "Reyes-Smith", phone: null)));

        var item = Assert.Single(second.Items);
        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, item.Status);
        Assert.False(item.Candidate!.Created);
        Assert.False(item.Candidate.MatchedExisting);
        Assert.True(item.Candidate.Applied);
        Assert.Equal(first.Items[0].Candidate!.CandidateId, item.Candidate.CandidateId);
        Assert.Equal("Danielle", item.Candidate.FirstName);
        Assert.Null(item.Candidate.Phone);   // this client's own view records what it sent
        var row = Row(item.Candidate.CandidateId);
        Assert.Equal("Danielle", row.FirstName);
        Assert.Equal("Reyes-Smith", row.LastName);
        Assert.Equal("+15125550100", row.Phone);
        Assert.Equal(1, CandidateCount());
    }

    [Fact]
    public async Task UpsertBatch_IdenticalReplay_ChangesNothingAndWritesNoExtraAuditEntry()
    {
        var service = Candidates(ClientA);
        var batch = Batch(Item("c-1", "one@example.com"), Item("c-2", "two@example.com"));
        var first = await service.UpsertBatch(batch);
        var auditBefore = AuditCount();

        var replay = await service.UpsertBatch(Batch(Item("c-1", "one@example.com"), Item("c-2", "two@example.com")));

        Assert.All(replay.Items, x => Assert.Equal(IntegrationBatchItemStatusConstants.Updated, x.Status));
        Assert.Equal(first.Items[0].Candidate!.UpdatedAt, replay.Items[0].Candidate!.UpdatedAt);
        Assert.Equal(auditBefore, AuditCount());
        Assert.Equal(2, CandidateCount());
    }

    [Fact]
    public async Task UpsertBatch_StaleSourceUpdatedAt_IsIgnoredAndChangesNothing_WhileTheOthersApply()
    {
        var service = Candidates(ClientA);
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        var first = await service.UpsertBatch(Batch(Item("c-1", "one@example.com", first: "Newer", sourceUpdatedAt: t), Item("c-2", "two@example.com", first: "Keep", sourceUpdatedAt: t)));
        var auditBefore = AuditCount();

        var second = await service.UpsertBatch(Batch(
            Item("c-1", "one@example.com", first: "Older", sourceUpdatedAt: t.AddHours(-1)),
            Item("c-2", "two@example.com", first: "Changed", sourceUpdatedAt: t.AddMinutes(1)),
            Item("c-3", "three@example.com", first: "Fresh", sourceUpdatedAt: t.AddHours(-5))));

        Assert.Equal(IntegrationBatchItemStatusConstants.Ignored, second.Items[0].Status);
        Assert.False(second.Items[0].Candidate!.Applied);
        Assert.False(second.Items[0].Candidate!.Created);
        Assert.Equal("Newer", second.Items[0].Candidate!.FirstName);   // the stored view
        Assert.Equal("Newer", Row(first.Items[0].Candidate!.CandidateId).FirstName);
        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, second.Items[1].Status);
        Assert.Equal("Changed", Row(first.Items[1].Candidate!.CandidateId).FirstName);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, second.Items[2].Status);   // nothing stored yet: any sourceUpdatedAt applies
        Assert.Equal(3, second.Succeeded);
        Assert.True(AuditCount() > auditBefore);
    }

    [Fact]
    public async Task UpsertBatch_OnlyStaleItems_ReturnsThemIgnored_AndWritesNothing()
    {
        var service = Candidates(ClientA);
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        await service.UpsertBatch(Batch(Item("c-1", sourceUpdatedAt: t)));
        var auditBefore = AuditCount();

        var result = await service.UpsertBatch(Batch(Item("c-1", first: "Older", sourceUpdatedAt: t.AddDays(-1))));

        Assert.Equal(IntegrationBatchItemStatusConstants.Ignored, Assert.Single(result.Items).Status);
        Assert.Equal(1, result.Succeeded);
        Assert.Equal(auditBefore, AuditCount());
    }

    [Fact]
    public async Task UpsertBatch_SourceUpdatedAt_EqualNewerAndOmittedApply_AndOmittedKeepsTheStoredOne()
    {
        var service = Candidates(ClientA);
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        var first = await service.UpsertBatch(Batch(Item("c-1", first: "One", sourceUpdatedAt: t)));

        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, (await service.UpsertBatch(Batch(Item("c-1", first: "Two", sourceUpdatedAt: t)))).Items[0].Status);
        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, (await service.UpsertBatch(Batch(Item("c-1", first: "Three", sourceUpdatedAt: t.AddMinutes(1))))).Items[0].Status);
        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, (await service.UpsertBatch(Batch(Item("c-1", first: "Four", sourceUpdatedAt: null)))).Items[0].Status);
        Assert.Equal("Four", Row(first.Items[0].Candidate!.CandidateId).FirstName);
        Assert.Equal(IntegrationBatchItemStatusConstants.Ignored, (await service.UpsertBatch(Batch(Item("c-1", first: "Old", sourceUpdatedAt: t)))).Items[0].Status);
    }

    [Fact]
    public async Task UpsertBatch_EmailOfAnotherCandidate_FailsOnlyThatItemWith409_AndChangesNothingForIt()
    {
        var service = Candidates(ClientA);
        var first = await service.UpsertBatch(Batch(Item("c-1", "mine@example.com"), Item("c-2", "other@example.com", first: "Other")));
        SeedCandidate("taken@example.com");

        var result = await service.UpsertBatch(Batch(
            Item("c-1", "TAKEN@example.com", first: "Renamed"),       // moves onto a HireHub candidate's email
            Item("c-2", "other@example.com", first: "OtherChanged"),
            Item("c-3", "c3@example.com", first: "Fresh")));

        var failed = result.Items[0];
        Assert.Equal(IntegrationBatchItemStatusConstants.Failed, failed.Status);
        Assert.Null(failed.Candidate);
        Assert.Equal("email_belongs_to_another_candidate", failed.Error!.Code);
        Assert.Equal(409, failed.Error.Status);
        Assert.Equal(1, result.Failed);
        Assert.Equal(2, result.Succeeded);
        var row = Row(first.Items[0].Candidate!.CandidateId);
        Assert.Equal("mine@example.com", row.Email);
        Assert.Equal("Dana", row.FirstName);   // nothing at all was changed for the refused item
        Assert.Equal("OtherChanged", Row(first.Items[1].Candidate!.CandidateId).FirstName);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[2].Status);
    }

    [Fact]
    public async Task UpsertBatch_EmailChange_ToTheEmailOfAnotherLinkedCandidate_ConflictsEvenWhenOtherItemsApply()
    {
        var service = Candidates(ClientA);
        await service.UpsertBatch(Batch(Item("c-1", "one@example.com"), Item("c-2", "two@example.com")));

        // c-3 is new with a fresh email; c-1 then asks for c-2's email: refused, as the single upsert would refuse it.
        var result = await service.UpsertBatch(Batch(Item("c-3", "three@example.com"), Item("c-1", "two@example.com")));

        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[0].Status);
        Assert.Equal("email_belongs_to_another_candidate", result.Items[1].Error!.Code);
        Assert.Equal("one@example.com", (await service.Get("c-1")).Email);
    }

    [Fact]
    public async Task UpsertBatch_RepeatedExternalId_FailsTheLaterItemAsDuplicateInBatch()
    {
        var result = await Candidates(ClientA).UpsertBatch(Batch(
            Item("c-1", "one@example.com", first: "First"),
            Item("c-2", "two@example.com"),
            Item("c-1", "uno@example.com", first: "Second")));

        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[0].Status);
        var duplicate = result.Items[2];
        Assert.Equal(IntegrationBatchItemStatusConstants.Failed, duplicate.Status);
        Assert.Equal("duplicate_in_batch", duplicate.Error!.Code);
        Assert.Equal(422, duplicate.Error.Status);
        Assert.Equal("c-1", duplicate.ExternalId);
        Assert.Equal("First", (await Candidates(ClientA).Get("c-1")).FirstName);
        Assert.Equal(2, CandidateCount());
    }

    [Fact]
    public async Task UpsertBatch_ExternalIdsAreCaseSensitive_NotDuplicates()
    {
        var result = await Candidates(ClientA).UpsertBatch(Batch(Item("abc", "one@example.com"), Item("ABC", "two@example.com")));

        Assert.Equal(2, result.Succeeded);
        Assert.NotEqual(result.Items[0].Candidate!.CandidateId, result.Items[1].Candidate!.CandidateId);
    }

    [Fact]
    public async Task UpsertBatch_InvalidItems_FailWithValidationFailed_WhileTheOthersApply()
    {
        var result = await Candidates(ClientA).UpsertBatch(Batch(
            Item("ok-1", "ok@example.com"),
            Item("bad id", "a@example.com"),                           // external id
            Item("c-3", "not-an-email"),                               // email
            Item("c-4", "d@example.com", first: " "),                  // first name
            Item("c-5", "e@example.com", last: new string('x', 101)),  // length
            Item("", "f@example.com"),                                  // no external id at all
            Item("ok-2", "ok2@example.com")));

        Assert.Equal(new[] { IntegrationBatchItemStatusConstants.Created, IntegrationBatchItemStatusConstants.Failed, IntegrationBatchItemStatusConstants.Failed,
            IntegrationBatchItemStatusConstants.Failed, IntegrationBatchItemStatusConstants.Failed, IntegrationBatchItemStatusConstants.Failed, IntegrationBatchItemStatusConstants.Created },
            result.Items.Select(x => x.Status));
        Assert.All(result.Items.Where(x => x.Status == IntegrationBatchItemStatusConstants.Failed), x =>
        {
            Assert.Equal("validation_failed", x.Error!.Code);
            Assert.Equal(422, x.Error.Status);
            Assert.False(string.IsNullOrWhiteSpace(x.Error.Message));
        });
        Assert.Equal("", result.Items[5].ExternalId);
        Assert.Equal(5, result.Failed);
        Assert.Equal(2, result.Succeeded);
        Assert.Equal(2, CandidateCount());
    }

    [Fact]
    public async Task UpsertBatch_EmptyOversizedOrNullItemList_Is422WithoutTouchingAnything()
    {
        var service = Candidates(ClientA);

        await Assert.ThrowsAsync<RequestValidationException>(() => service.UpsertBatch(new BatchUpsertIntegrationCandidatesModel { Items = [] }));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.UpsertBatch(new BatchUpsertIntegrationCandidatesModel { Items = null! }));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.UpsertBatch(Batch(
            Enumerable.Range(0, BatchUpsertIntegrationCandidatesModel.MaxItems + 1).Select(i => Item($"c-{i}", $"p{i}@example.com")).ToArray())));
        Assert.Equal(0, CandidateCount());

        // Exactly the maximum is fine.
        var full = await service.UpsertBatch(Batch(Enumerable.Range(0, BatchUpsertIntegrationCandidatesModel.MaxItems).Select(i => Item($"c-{i}", $"p{i}@example.com")).ToArray()));
        Assert.Equal(BatchUpsertIntegrationCandidatesModel.MaxItems, full.Succeeded);
        Assert.Equal(BatchUpsertIntegrationCandidatesModel.MaxItems, CandidateCount());
    }

    [Fact]
    public async Task UpsertBatch_WithoutABoundClient_Throws()
    {
        var unbound = GetService<IntegrationCandidateService>(new Nullref.HireHub.Services.Core.Features.IntegrationClient.Services.IntegrationClientContextService(),
            GetService<Nullref.HireHub.Services.Core.Features.Candidate.Services.CandidateService>(
                GetService<Nullref.HireHub.Services.Core.Features.Audit.Services.AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), new RecordingTrigger()),
            new FakeResumeStorageService(), ApplicationViewBuilder(), GetService<Nullref.HireHub.Services.Core.Features.Audit.Services.AuditService>());

        await Assert.ThrowsAsync<InvalidOperationException>(() => unbound.UpsertBatch(Batch(Item("c-1"))));
        await Assert.ThrowsAsync<InvalidOperationException>(() => unbound.UnlinkBatch(Unlink("c-1")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => unbound.UploadResumeBatch(Resumes(ResumeItem("c-1"))));
    }

    [Fact]
    public async Task UpsertBatch_AuditsEveryWriteInBulk_WithTheMachineActor_AndEachHashCoversThem()
    {
        var existing = SeedCandidate("match@example.com");

        var result = await Candidates(ClientA).UpsertBatch(Batch(Item("c-1", "new@example.com"), Item("c-2", "match@example.com", first: "Changed")));

        var entries = AuditEntries();
        var newId = result.Items[0].Candidate!.CandidateId;
        Assert.Contains(entries, e => e.SubjectType == AuditSubjectTypeConstants.Candidate && e.SubjectId == newId && e.Action == AuditActionConstants.Create);
        Assert.Contains(entries, e => e.SubjectType == AuditSubjectTypeConstants.Candidate && e.SubjectId == existing && e.Action == AuditActionConstants.Update);
        Assert.Equal(2, entries.Count(e => e.SubjectType == AuditSubjectTypeConstants.ExternalReference && e.Action == AuditActionConstants.Create));
        Assert.All(entries, e =>
        {
            Assert.Equal(TokenA, e.ActorApiTokenId);
            Assert.Equal(ClientA, e.ActorIntegrationClientId);
            Assert.Null(e.ActorUserId);
            Assert.True(AuditEntryHasher.Verifies(e));
        });
    }

    [Fact]
    public async Task UpsertBatch_ThenSingleUpsertBuildingBlock_AgreeOnTheSameRows()
    {
        // The batch and the single building block (its fallback) apply the same rules to the same rows.
        var batch = await Candidates(ClientA).UpsertBatch(Batch(Item("c-1", "one@example.com", first: "Batch")));
        var single = await Candidates(ClientA).Upsert("c-1", Body("one@example.com", first: "Single"));

        Assert.Equal(batch.Items[0].Candidate!.CandidateId, single.CandidateId);
        Assert.False(single.Created);
        Assert.Equal("Single", Row(single.CandidateId).FirstName);
    }

    // ---------- unlink batch ----------

    [Fact]
    public async Task UnlinkBatch_RemovesOnlyThisClientsReferences_KeepsCandidatesAndOtherClientsLinks()
    {
        await Candidates(ClientA).UpsertBatch(Batch(Item("a-1", "one@example.com"), Item("a-2", "two@example.com"), Item("a-3", "three@example.com")));
        await Candidates(ClientB).UpsertBatch(Batch(Item("b-1", "one@example.com")));

        var result = await Candidates(ClientA).UnlinkBatch(Unlink("a-1", "a-2"));

        Assert.Equal(2, result.Succeeded);
        Assert.Equal(0, result.Failed);
        Assert.All(result.Items, x =>
        {
            Assert.Equal(IntegrationBatchItemStatusConstants.Updated, x.Status);
            Assert.Null(x.Candidate);
            Assert.Null(x.Error);
        });
        Assert.Equal(new[] { "a-1", "a-2" }, result.Items.Select(x => x.ExternalId));
        await Assert.ThrowsAsync<CodedNotFoundException>(() => Candidates(ClientA).Get("a-1"));
        await Assert.ThrowsAsync<CodedNotFoundException>(() => Candidates(ClientA).Get("a-2"));
        Assert.Equal("a-3", (await Candidates(ClientA).Get("a-3")).ExternalId);
        Assert.Equal("b-1", (await Candidates(ClientB).Get("b-1")).ExternalId);
        Assert.Equal(3, CandidateCount());
    }

    [Fact]
    public async Task UnlinkBatch_UnknownForeignAndAlreadyUnlinkedIds_FailWithCandidateNotFound_WhileTheOthersApply()
    {
        await Candidates(ClientA).UpsertBatch(Batch(Item("a-1", "one@example.com"), Item("a-2", "two@example.com")));
        await Candidates(ClientB).UpsertBatch(Batch(Item("b-only", "b@example.com")));

        var result = await Candidates(ClientA).UnlinkBatch(Unlink("a-1", "nope", "b-only"));
        var again = await Candidates(ClientA).UnlinkBatch(Unlink("a-1"));

        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, result.Items[0].Status);
        Assert.Equal(new[] { "candidate_not_found", "candidate_not_found" }, result.Items.Skip(1).Select(x => x.Error!.Code));
        Assert.All(result.Items.Skip(1), x =>
        {
            Assert.Equal(IntegrationBatchItemStatusConstants.Failed, x.Status);
            Assert.Equal(404, x.Error!.Status);
        });
        Assert.Equal(result.Items[1].Error!.Message, result.Items[2].Error!.Message);   // another client's id is indistinguishable from an unknown one
        Assert.Equal(1, result.Succeeded);
        Assert.Equal(2, result.Failed);
        Assert.Equal("candidate_not_found", Assert.Single(again.Items).Error!.Code);
        Assert.Equal("b-only", (await Candidates(ClientB).Get("b-only")).ExternalId);
        Assert.Equal("a-2", (await Candidates(ClientA).Get("a-2")).ExternalId);
    }

    [Fact]
    public async Task UnlinkBatch_RepeatedExternalId_FailsTheLaterItemAsDuplicateInBatch_AndInvalidIdsFailOnTheirItem()
    {
        await Candidates(ClientA).UpsertBatch(Batch(Item("a-1")));

        var result = await Candidates(ClientA).UnlinkBatch(Unlink("a-1", "a-1", "bad id", ""));

        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, result.Items[0].Status);
        Assert.Equal("duplicate_in_batch", result.Items[1].Error!.Code);
        Assert.Equal("validation_failed", result.Items[2].Error!.Code);
        Assert.Equal("validation_failed", result.Items[3].Error!.Code);
        Assert.Equal(1, result.Succeeded);
        Assert.Equal(3, result.Failed);
    }

    [Fact]
    public async Task UnlinkBatch_WritesOneAuditEntryPerReferenceUnderTheTokenAndClient()
    {
        await Candidates(ClientA).UpsertBatch(Batch(Item("a-1", "one@example.com"), Item("a-2", "two@example.com")));
        Guid[] referenceIds;
        using (var before = OpenTenantContext())
            referenceIds = before.ExternalReference.Select(x => x.Id).ToArray();

        await Candidates(ClientA).UnlinkBatch(Unlink("a-1", "a-2"));

        var deletes = AuditEntries().Where(x => x.SubjectType == AuditSubjectTypeConstants.ExternalReference && x.Action == AuditActionConstants.Delete).ToList();
        Assert.Equal(2, deletes.Count);
        Assert.Equal(referenceIds.OrderBy(x => x), deletes.Select(x => x.SubjectId).OrderBy(x => x));
        Assert.All(deletes, e =>
        {
            Assert.Equal(TokenA, e.ActorApiTokenId);
            Assert.Equal(ClientA, e.ActorIntegrationClientId);
            Assert.Null(e.ActorUserId);
            Assert.True(AuditEntryHasher.Verifies(e));
        });
    }

    [Fact]
    public async Task UnlinkBatch_ThenUpsertBatch_RelinksToTheSameCandidateByEmail()
    {
        var service = Candidates(ClientA);
        var first = await service.UpsertBatch(Batch(Item("c-1")));
        await service.UnlinkBatch(Unlink("c-1"));

        var again = await service.UpsertBatch(Batch(Item("c-1")));

        Assert.Equal(IntegrationBatchItemStatusConstants.Created, again.Items[0].Status);
        Assert.True(again.Items[0].Candidate!.MatchedExisting);
        Assert.Equal(first.Items[0].Candidate!.CandidateId, again.Items[0].Candidate!.CandidateId);
    }

    [Fact]
    public async Task UnlinkBatch_EmptyOrOversizedItemList_Is422()
    {
        var service = Candidates(ClientA);

        await Assert.ThrowsAsync<RequestValidationException>(() => service.UnlinkBatch(new IntegrationCandidateActionBatchModel { Items = [] }));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.UnlinkBatch(
            Unlink(Enumerable.Range(0, IntegrationCandidateActionBatchModel.MaxItems + 1).Select(i => $"c-{i}").ToArray())));
    }

    // ---------- resume batch ----------

    [Theory]
    [InlineData("resume.pdf", "application/pdf")]
    [InlineData("resume.DOC", "application/msword")]
    [InlineData("resume.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    public async Task UploadResumeBatch_AcceptsPdfDocAndDocx(string name, string contentType)
    {
        var storage = new FakeResumeStorageService();
        var service = Candidates(ClientA, storage: storage);
        var first = await service.UpsertBatch(Batch(Item("c-1")));

        var result = await service.UploadResumeBatch(Resumes(ResumeItem("c-1", name, contentType: contentType)));

        var item = Assert.Single(result.Items);
        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, item.Status);
        Assert.True(item.Candidate!.HasResume);
        Assert.Equal(name, item.Candidate.ResumeFileName);
        Assert.False(item.Candidate.Created);
        Assert.Equal(first.Items[0].Candidate!.CandidateId, item.Candidate.CandidateId);
        var row = Row(item.Candidate.CandidateId);
        Assert.Equal(name, row.ResumeFileName);
        Assert.Matches("^[0-9a-f]{32}$", row.ResumeUrl!);
        Assert.NotNull(await storage.Read(row.ResumeUrl!));
        Assert.True((await service.Get("c-1")).HasResume);
    }

    [Fact]
    public async Task UploadResumeBatch_SeveralCandidates_OneResultEachInOrder_LatestUploadWins()
    {
        var service = Candidates(ClientA);
        var created = await service.UpsertBatch(Batch(Item("c-1", "one@example.com"), Item("c-2", "two@example.com")));
        await service.UploadResumeBatch(Resumes(ResumeItem("c-1", "first.pdf")));
        var firstKey = Row(created.Items[0].Candidate!.CandidateId).ResumeUrl;

        var result = await service.UploadResumeBatch(Resumes(ResumeItem("c-2", "two.pdf"), ResumeItem("c-1", "second.pdf")));

        Assert.Equal(new[] { "c-2", "c-1" }, result.Items.Select(x => x.ExternalId));
        Assert.Equal(2, result.Succeeded);
        Assert.Equal("second.pdf", Row(created.Items[0].Candidate!.CandidateId).ResumeFileName);
        Assert.NotEqual(firstKey, Row(created.Items[0].Candidate!.CandidateId).ResumeUrl);
        Assert.Equal("two.pdf", (await service.Get("c-2")).ResumeFileName);
    }

    [Fact]
    public async Task UploadResumeBatch_PerItemFailures_AreCodedAndDoNotStopTheOthers_AndStoreNothingForThem()
    {
        var storage = new FakeResumeStorageService();
        var service = Candidates(ClientA, storage: storage);
        var created = await service.UpsertBatch(Batch(Item("c-1", "one@example.com"), Item("c-2", "two@example.com"), Item("c-3", "three@example.com"),
            Item("c-4", "four@example.com"), Item("c-5", "five@example.com"), Item("c-6", "six@example.com")));
        await Candidates(ClientB).UpsertBatch(Batch(Item("b-only", "b@example.com")));

        var result = await service.UploadResumeBatch(Resumes(
            ResumeItem("c-1"),                                                    // ok
            ResumeItem("c-2", "resume.exe"),                                      // wrong type
            ResumeItem("c-3", "resume.pdf", contentType: "application/msword"),   // extension and content type disagree
            ResumeItem("c-4", size: 0),                                           // empty
            ResumeItem("c-5", size: (int)ResumeUploadConstraints.MaxBytes + 1),   // over the limit (bytes present)
            new UploadIntegrationCandidateResumeItemModel { ExternalId = "c-6", FileName = "big.pdf", ContentType = "application/pdf", TooLarge = true },   // over the limit (not read)
            ResumeItem("missing"),                                                // unknown candidate
            ResumeItem("b-only"),                                                 // another client's candidate
            ResumeItem("bad id"),                                                 // invalid external id
            ResumeItem("c-1", "again.pdf"),                                       // repeated id
            ResumeItem("c-2", "fine.pdf")));                                      // c-2 again: duplicate even though its first item failed

        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, result.Items[0].Status);
        Assert.Equal(new[] { "validation_failed", "validation_failed", "validation_failed", "payload_too_large", "payload_too_large", "candidate_not_found", "candidate_not_found", "validation_failed", "duplicate_in_batch", "duplicate_in_batch" },
            result.Items.Skip(1).Select(x => x.Error!.Code));
        Assert.Equal(new[] { 422, 422, 422, 413, 413, 404, 404, 422, 422, 422 }, result.Items.Skip(1).Select(x => x.Error!.Status));
        Assert.All(result.Items.Skip(1), x =>
        {
            Assert.Equal(IntegrationBatchItemStatusConstants.Failed, x.Status);
            Assert.Null(x.Candidate);
        });
        Assert.Equal(1, result.Succeeded);
        Assert.Equal(10, result.Failed);

        Assert.True((await service.Get("c-1")).HasResume);
        Assert.Equal("resume.pdf", Row(created.Items[0].Candidate!.CandidateId).ResumeFileName);
        foreach (var id in new[] { "c-2", "c-3", "c-4", "c-5", "c-6" })
            Assert.False((await service.Get(id)).HasResume);
        Assert.False((await Candidates(ClientB).Get("b-only")).HasResume);
    }

    [Fact]
    public async Task UploadResumeBatch_KeepsOnlyTheBaseFileName_AndWritesOneCandidateAuditEntryPerStoredResume()
    {
        var service = Candidates(ClientA);
        var created = await service.UpsertBatch(Batch(Item("c-1", "one@example.com"), Item("c-2", "two@example.com")));
        var auditBefore = AuditEntries().Count;

        var result = await service.UploadResumeBatch(Resumes(ResumeItem("c-1", "..\\..\\etc/passwd\\evil\u0007.pdf"), ResumeItem("c-2", "ok.pdf"), ResumeItem("c-3", "x.pdf")));

        Assert.Equal("evil.pdf", result.Items[0].Candidate!.ResumeFileName);
        var entries = AuditEntries();
        Assert.Equal(2, entries.Count - auditBefore);
        Assert.Equal(2, entries.Count(e => e.SubjectType == AuditSubjectTypeConstants.Candidate && e.Action == AuditActionConstants.Update
            && (e.SubjectId == created.Items[0].Candidate!.CandidateId || e.SubjectId == created.Items[1].Candidate!.CandidateId)));
        Assert.All(entries, e =>
        {
            Assert.Equal(ClientA, e.ActorIntegrationClientId);
            Assert.True(AuditEntryHasher.Verifies(e));
        });
    }

    [Fact]
    public async Task UploadResumeBatch_EmptyOrTooManyFiles_Is422_ExactlyTwentyIsAccepted()
    {
        var service = Candidates(ClientA);
        await service.UpsertBatch(Batch(Enumerable.Range(0, 21).Select(i => Item($"c-{i}", $"p{i}@example.com")).ToArray()));

        await Assert.ThrowsAsync<RequestValidationException>(() => service.UploadResumeBatch(Resumes()));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.UploadResumeBatch(Resumes(
            Enumerable.Range(0, UploadIntegrationCandidateResumesModel.MaxItems + 1).Select(i => ResumeItem($"c-{i}")).ToArray())));

        var full = await service.UploadResumeBatch(Resumes(Enumerable.Range(0, UploadIntegrationCandidateResumesModel.MaxItems).Select(i => ResumeItem($"c-{i}")).ToArray()));
        Assert.Equal(UploadIntegrationCandidateResumesModel.MaxItems, full.Succeeded);
    }

    [Fact]
    public async Task UploadResumeBatch_ExactlyTenMegabytesIsAccepted()
    {
        var service = Candidates(ClientA);
        await service.UpsertBatch(Batch(Item("c-1")));

        var result = await service.UploadResumeBatch(Resumes(ResumeItem("c-1", size: (int)ResumeUploadConstraints.MaxBytes)));

        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, Assert.Single(result.Items).Status);
    }

    // ---------- structure ----------

    [Fact]
    public void Service_HasNoAutomationDependency_AndReadsTheClientFromContext()
    {
        var constructor = Assert.Single(typeof(IntegrationCandidateService).GetConstructors());
        var parameters = constructor.GetParameters().Select(x => x.ParameterType).ToList();

        Assert.DoesNotContain(typeof(Nullref.HireHub.Services.Core.Features.Automation.Services.IAutomationTriggerService), parameters);
        Assert.Contains(typeof(Nullref.HireHub.Services.Core.Features.IntegrationClient.Services.IIntegrationClientContextService), parameters);
        Assert.DoesNotContain(typeof(UpsertIntegrationCandidateModel).GetProperties(), p => p.Name.Contains("ClientId", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(typeof(IntegrationCandidateModel).GetProperties(), p => p.Name.Contains("ClientId", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Model_NeverExposesTags_Notes_Referral_OrIdentityVerification()
    {
        var names = typeof(IntegrationCandidateModel).GetProperties().Select(p => p.Name).ToList();
        foreach (var forbidden in new[] { "Tags", "Notes", "ReferredByUserId", "IdentityVerificationStatus", "Source", "ResumeUrl" })
            Assert.DoesNotContain(forbidden, names);
    }
}
