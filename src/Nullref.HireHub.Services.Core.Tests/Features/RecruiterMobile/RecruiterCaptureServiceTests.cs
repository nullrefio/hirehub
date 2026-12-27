using Nullref.HireHub.Services.Core.Filtering;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Notification.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

/// <summary>An <see cref="IResumeCaptureParser"/> that returns a fixed draft, so the choreography is tested without the engine.</summary>
public class FakeResumeCaptureParser(ResumeCaptureFieldsModel? result) : IResumeCaptureParser
{
    public ResumeCaptureFieldsModel? Result { get; set; } = result;

    public List<string> Extensions { get; } = [];

    public Task<ResumeCaptureFieldsModel?> Parse(byte[] fileBytes, string fileExtension)
    {
        Extensions.Add(fileExtension);
        return Task.FromResult(Result);
    }
}

/// <summary>Event CV capture: the draft step stores and parses without creating anything; the confirm step creates the candidate (source Event) and optionally the application, with the career site's duplicate rule.</summary>
public class RecruiterCaptureServiceTests : NotificationTestBase
{
    private static readonly byte[] Pdf = [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34, 0x0A, 0x25, 0xE2, 0xE3];

    private readonly FakeResumeStorageService _storage = new();
    private readonly FakeResumeCaptureParser _parser = new(new ResumeCaptureFieldsModel
    {
        FirstName = "Maya", LastName = "Okafor", Email = "Maya.Okafor@Example.com", Phone = "555-0142", Specialty = "ICU", YearsExperience = 9,
    });

    public RecruiterCaptureServiceTests()
    {
        SignInAs(UserId);
    }

    private RecruiterCaptureService Build()
    {
        var candidates = GetService<CandidateService>(GetService<AuditService>(), _storage, new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());
        var tickets = GetService<TicketService>(
            GetJobAuthorizationService(), GetService<AuditService>(), new TicketFilterEvaluator(), GetTicketEmailService(),
            GetTransitionRuleEvaluationService(), GetTransitionEffectExecutionService(), GetAutomationTriggerService(), null, BuildEvents());
        return GetService<RecruiterCaptureService>(_storage, _parser, candidates, tickets);
    }

    private Guid SeedJob(bool open = true, Guid? recruiter = null)
    {
        using var context = OpenTenantContext();
        var job = new TenantEntity.Job { Title = "ICU RN", PipelineId = context.Pipeline.Single(x => x.IsDefault).Id, IsOpen = open, RecruiterUserId = recruiter };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    private static CaptureConfirmModel Confirmed(string? key = null, Guid? jobId = null) => new()
    {
        CaptureKey = key, FileName = "maya.pdf", FirstName = "Maya", LastName = "Okafor", Email = "maya.okafor@example.com", Phone = "555-0142", Specialty = "ICU", Note = "Met at the Dallas expo", JobId = jobId,
    };

    private async Task<string> Store() => await _storage.Store(Pdf, "application/pdf");

    private List<TenantEntity.Candidate> Candidates()
    {
        using var context = OpenTenantContext();
        return context.Candidate.AsNoTracking().ToList();
    }

    // ---------- draft ----------

    [Fact]
    public async Task Parse_StoresTheFile_ReadsTheDraft_AndCreatesNothing()
    {
        var draft = await Build().Parse(new CaptureFileModel { FileName = "scan 1.pdf", Content = Pdf });

        Assert.True(draft.Parsed);
        Assert.Equal("Maya", draft.FirstName);
        Assert.Equal("Okafor", draft.LastName);
        Assert.Equal("Maya.Okafor@Example.com", draft.Email);
        Assert.Equal("555-0142", draft.Phone);
        Assert.Equal("ICU", draft.Specialty);
        Assert.Equal(9, draft.YearsExperience);
        Assert.Equal("scan 1.pdf", draft.FileName);
        Assert.Equal(["pdf"], _parser.Extensions);
        var stored = await _storage.Read(draft.CaptureKey);
        Assert.Equal(Pdf, stored!.Value.Bytes);
        Assert.Equal("application/pdf", stored.Value.ContentType);
        Assert.Empty(Candidates().Where(x => x.FirstName == "Maya"));
        Assert.Null(draft.Duplicate);
    }

    [Fact]
    public async Task Parse_WhenTheEngineFindsNothing_StillStoresAndReturnsAnEmptyDraft()
    {
        _parser.Result = null;

        var draft = await Build().Parse(new CaptureFileModel { FileName = "scan.pdf", Content = Pdf });

        Assert.False(draft.Parsed);
        Assert.Null(draft.FirstName);
        Assert.NotNull(await _storage.Read(draft.CaptureKey));
    }

    [Fact]
    public async Task Parse_FlagsAnExistingCandidateWithTheSameEmail_IgnoringCase()
    {
        var existing = SeedTicket("MAYA.OKAFOR@example.com").CandidateId;

        var draft = await Build().Parse(new CaptureFileModel { FileName = "scan.pdf", Content = Pdf });

        Assert.Equal(existing, draft.Duplicate!.CandidateId);
        Assert.Equal("Nia Nurse", draft.Duplicate.FullName);
    }

    [Fact]
    public async Task Parse_ADocxAndADoc_AreAccepted_ByTheirBytes()
    {
        var docx = await Build().Parse(new CaptureFileModel { FileName = "cv", Content = [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00] });
        var doc = await Build().Parse(new CaptureFileModel { FileName = "cv.docx", Content = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0x00] });

        Assert.Equal("cv.docx", docx.FileName);
        Assert.Equal("cv.doc", doc.FileName);   // the proven type wins over the name
        Assert.Equal(["docx", "doc"], _parser.Extensions);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("exe")]
    [InlineData("text")]
    [InlineData("jpeg")]
    public async Task Parse_ThatIsNotACv_Is422_FileNotSupported(string kind)
    {
        byte[] bytes = kind switch
        {
            "empty" => [],
            "exe" => [0x4D, 0x5A, 0x90, 0x00, 0x03],
            "jpeg" => [0xFF, 0xD8, 0xFF, 0xE0, 0x00],
            _ => "just text"u8.ToArray(),
        };

        var error = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Build().Parse(new CaptureFileModel { FileName = "cv.pdf", Content = bytes }));

        Assert.Equal("file_not_supported", error.Code);
    }

    [Fact]
    public async Task Parse_OverTenMegabytes_Is422_FileTooLarge()
    {
        var big = new byte[10 * 1024 * 1024 + 1];
        Pdf.CopyTo(big, 0);

        var error = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Build().Parse(new CaptureFileModel { FileName = "cv.pdf", Content = big }));

        Assert.Equal("file_too_large", error.Code);
    }

    [Fact]
    public void FileNames_AreReducedToASafeDisplayName()
    {
        Assert.Equal("cv.pdf", CaptureFileRules.SafeFileName("../../etc/cv.pdf", "pdf"));
        Assert.Equal("cv.pdf", CaptureFileRules.SafeFileName(@"C:\scans\cv.pdf", "pdf"));
        Assert.Equal("cv.pdf", CaptureFileRules.SafeFileName(null, "pdf"));
        Assert.Equal("maya.pdf", CaptureFileRules.SafeFileName("maya.jpg", "pdf"));
        Assert.True(CaptureFileRules.SafeFileName(new string('a', 400) + ".pdf", "pdf").Length <= 125);
    }

    // ---------- confirm ----------

    [Fact]
    public async Task Confirm_CreatesTheCandidate_WithSourceEvent_TheResume_ASpecialtyTag_AndTheNote()
    {
        var key = await Store();

        var result = await Build().Confirm(Confirmed(key));

        Assert.True(result.CandidateCreated);
        Assert.Null(result.ApplicationId);
        Assert.Equal("Maya Okafor", result.FullName);
        using var context = OpenTenantContext();
        var candidate = context.Candidate.Single(x => x.Id == result.CandidateId);
        Assert.Equal("Event", candidate.Source);
        Assert.Equal("maya.okafor@example.com", candidate.Email);
        Assert.Equal("555-0142", candidate.Phone);
        Assert.Equal(key, candidate.ResumeUrl);
        Assert.Equal("maya.pdf", candidate.ResumeFileName);
        Assert.Equal(["ICU"], candidate.Tags);
        var note = context.CandidateNote.Single(x => x.CandidateId == candidate.Id);
        Assert.Equal("Met at the Dallas expo", note.Body);
        Assert.Equal(UserId, note.AuthorUserId);
        Assert.Contains(context.CandidateSourceHistory, x => x.CandidateId == candidate.Id && x.Source == "Event");
        Assert.Contains(context.AuditEntry, x => x.SubjectType == AuditSubjectTypeConstants.Candidate && x.SubjectId == candidate.Id);
    }

    [Fact]
    public async Task Confirm_WithAJob_AlsoCreatesTheApplication_WithSourceEvent_AndTheOwnersAreNotified()
    {
        var owner = NewUser(PermissionConstants.ViewCandidates);
        var jobId = SeedJob(recruiter: owner);

        var result = await Build().Confirm(Confirmed(await Store(), jobId));

        Assert.NotNull(result.ApplicationId);
        Assert.False(result.AlreadyApplied);
        using var context = OpenTenantContext();
        var ticket = context.Ticket.Single(x => x.Id == result.ApplicationId);
        Assert.Equal(result.CandidateId, ticket.CandidateId);
        Assert.Equal(jobId, ticket.JobId);
        Assert.Equal("Event", ticket.Source);
        Assert.Equal("Maya Okafor", ticket.Title);
        Assert.Contains(context.TicketStageTransition, x => x.TicketId == ticket.Id && x.FromStageId == null && x.ActorUserId == UserId);
        Assert.Equal(StaffParty(owner), Assert.Single(Rows(), x => x.Type == NotificationTypeConstants.NewApplicant).PartyId);
    }

    [Fact]
    public async Task Confirm_WithoutAKey_CreatesTheCandidateWithoutAResume()
    {
        var result = await Build().Confirm(Confirmed());

        using var context = OpenTenantContext();
        Assert.Null(context.Candidate.Single(x => x.Id == result.CandidateId).ResumeUrl);
    }

    [Fact]
    public async Task Confirm_WithoutAnEmail_Creates_AndNeverMatchesADuplicate()
    {
        var model = Confirmed();
        model.Email = null;

        var first = await Build().Confirm(model);
        var second = await Build().Confirm(model);

        Assert.NotEqual(first.CandidateId, second.CandidateId);
    }

    [Fact]
    public async Task Confirm_AnEmailThatIsAlreadyKnown_Is409_WithTheExistingCandidate_AndCreatesNothing()
    {
        var existing = SeedTicket("maya.okafor@example.com").CandidateId;
        var before = Candidates().Count;

        var key = await Store();
        var error = await Assert.ThrowsAsync<ConflictException>(() => Build().Confirm(Confirmed(key)));

        Assert.Equal("duplicate_candidate", error.Code);
        Assert.Equal(existing, error.Extensions!["existingCandidateId"]);
        Assert.Equal("Nia Nurse", error.Extensions["existingCandidateName"]);
        Assert.Equal(before, Candidates().Count);
    }

    [Fact]
    public async Task Confirm_ChoosingTheExistingCandidate_UsesThem_KeepsTheirDetails_AndFillsAMissingResume()
    {
        var seeded = SeedTicket("maya.okafor@example.com");
        var key = await Store();
        var before = Candidates().Count;

        var result = await Build().Confirm(Confirmed(key).UsingExisting(seeded.CandidateId));

        Assert.False(result.CandidateCreated);
        Assert.Equal(seeded.CandidateId, result.CandidateId);
        Assert.Equal(before, Candidates().Count);
        using var context = OpenTenantContext();
        var candidate = context.Candidate.Single(x => x.Id == seeded.CandidateId);
        Assert.Equal("Nia", candidate.FirstName);           // not overwritten by what was typed
        Assert.Equal(key, candidate.ResumeUrl);
        Assert.Contains("ICU", candidate.Tags);
        Assert.Single(context.CandidateNote.Where(x => x.CandidateId == seeded.CandidateId));
    }

    [Fact]
    public async Task Confirm_ChoosingAnExistingCandidate_KeepsTheirResume()
    {
        var seeded = SeedTicket("maya.okafor@example.com");
        using (var context = OpenTenantContext())
        {
            context.Candidate.Single(x => x.Id == seeded.CandidateId).ResumeUrl = "theirs";
            context.SaveChanges();
        }

        await Build().Confirm(Confirmed(await Store()).UsingExisting(seeded.CandidateId));

        using var check = OpenTenantContext();
        Assert.Equal("theirs", check.Candidate.Single(x => x.Id == seeded.CandidateId).ResumeUrl);
    }

    [Fact]
    public async Task Confirm_ChoosingSomeoneWhoDoesNotHaveThatEmail_StillCountsAsADuplicate()
    {
        SeedTicket("maya.okafor@example.com");
        var stranger = SeedTicket("other@example.com", jobTitle: "x").CandidateId;

        var error = await Assert.ThrowsAsync<ConflictException>(() => Build().Confirm(Confirmed().UsingExisting(stranger)));

        Assert.Equal("duplicate_candidate", error.Code);
    }

    [Fact]
    public async Task Confirm_ForAnExistingCandidateWhoAlreadyHasALiveApplication_ReportsIt_WithoutASecondOne()
    {
        var seeded = SeedTicket("maya.okafor@example.com");

        var result = await Build().Confirm(Confirmed(null, seeded.JobId).UsingExisting(seeded.CandidateId));

        Assert.True(result.AlreadyApplied);
        Assert.Equal(seeded.TicketId, result.ApplicationId);
        using var context = OpenTenantContext();
        Assert.Equal(1, context.Ticket.Count(x => x.JobId == seeded.JobId));
    }

    [Fact]
    public async Task Confirm_ForAnExistingCandidateAndANewJob_AddsTheApplication()
    {
        var seeded = SeedTicket("maya.okafor@example.com");
        var jobId = SeedJob();

        var result = await Build().Confirm(Confirmed(null, jobId).UsingExisting(seeded.CandidateId));

        Assert.False(result.AlreadyApplied);
        using var context = OpenTenantContext();
        Assert.Equal(seeded.CandidateId, context.Ticket.Single(x => x.Id == result.ApplicationId).CandidateId);
    }

    [Fact]
    public async Task Confirm_AClosedJob_Is422_AndCreatesNoCandidate()
    {
        var jobId = SeedJob(open: false);
        var before = Candidates().Count;

        var error = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Build().Confirm(Confirmed(null, jobId)));

        Assert.Equal("job_closed", error.Code);
        Assert.Equal(before, Candidates().Count);
    }

    [Fact]
    public async Task Confirm_AnUnknownJob_Is404()
        => await Assert.ThrowsAsync<EntityNotFoundException>(() => Build().Confirm(Confirmed(null, Guid.NewGuid())));

    [Fact]
    public async Task Confirm_AnExpiredOrForeignKey_Is422_CaptureExpired()
    {
        var error = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Build().Confirm(Confirmed(Guid.NewGuid().ToString("N"))));

        Assert.Equal("capture_expired", error.Code);
    }

    [Theory]
    [InlineData("not an email")]
    [InlineData("a@b")]
    [InlineData("two@@example.com")]
    public async Task Confirm_ABadEmail_Is422(string email)
    {
        var model = Confirmed();
        model.Email = email;

        var error = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Build().Confirm(model));

        Assert.Equal("email_invalid", error.Code);
    }

    [Theory]
    [InlineData("", "Okafor")]
    [InlineData("Maya", "   ")]
    public async Task Confirm_WithoutBothNames_IsRefused(string first, string last)
    {
        var model = Confirmed();
        model.FirstName = first;
        model.LastName = last;

        await Assert.ThrowsAnyAsync<Exception>(() => Build().Confirm(model));
        Assert.Empty(Candidates().Where(x => x.LastName == "Okafor"));
    }

    [Fact]
    public async Task Confirm_AnExistingCandidateAtTheTagLimit_StillSucceeds()
    {
        var seeded = SeedTicket("maya.okafor@example.com");
        using (var context = OpenTenantContext())
        {
            context.Candidate.Single(x => x.Id == seeded.CandidateId).Tags = Enumerable.Range(0, CandidateService.MaxTagsPerCandidate).Select(i => $"t{i}").ToList();
            context.SaveChanges();
        }

        var result = await Build().Confirm(Confirmed().UsingExisting(seeded.CandidateId));

        Assert.Equal(seeded.CandidateId, result.CandidateId);
    }
}

internal static class CaptureConfirmExtensions
{
    public static CaptureConfirmModel UsingExisting(this CaptureConfirmModel model, Guid existingCandidateId)
    {
        model.ExistingCandidateId = existingCandidateId;
        return model;
    }
}
