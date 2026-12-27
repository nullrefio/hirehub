using System.Text;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

/// <summary>Covers CandidateService.UploadResume (TIER0-CHUNK8-SPEC.md §0 Decision 4) — closes
/// the Chunk 7 gap where only the public application path could ever set
/// Candidate.ResumeUrl/ResumeFileName. Persists both fields, returns ParsedFields, audits like
/// Update, and tolerates a parse failure without ever rejecting the upload (Decision 3).</summary>
public class CandidateResumeUploadTests : TestBase
{
    private CandidateService BuildService(ParsedResumeFieldsModel? parseResult) => GetService<CandidateService>(
        GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(parseResult), GetJobAuthorizationService(), GetAutomationTriggerService());

    [Fact]
    public async Task UploadResume_PersistsResumeUrlAndResumeFileName()
    {
        var service = BuildService(null);
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        var result = await service.UploadResume(candidate.Id, new UploadCandidateResumeModel { FileBytes = Encoding.UTF8.GetBytes("resume bytes"), FileExtension = "pdf", FileName = "ada-resume.pdf" });

        Assert.False(string.IsNullOrEmpty(result.Candidate.ResumeUrl));
        Assert.Equal("ada-resume.pdf", result.Candidate.ResumeFileName);
    }

    [Fact]
    public async Task UploadResume_ReturnsParsedFieldsWhenParsingSucceeds()
    {
        var parsed = new ParsedResumeFieldsModel { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com", Phone = "555-1234" };
        var service = BuildService(parsed);
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "A", LastName = "L" });

        var result = await service.UploadResume(candidate.Id, new UploadCandidateResumeModel { FileBytes = Encoding.UTF8.GetBytes("resume bytes"), FileExtension = "pdf", FileName = "resume.pdf" });

        Assert.NotNull(result.ParsedFields);
        Assert.Equal("ada@example.com", result.ParsedFields!.Email);
    }

    [Fact]
    public async Task UploadResume_StillSucceedsWhenParsingReturnsNull()
    {
        var service = BuildService(null);
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        var result = await service.UploadResume(candidate.Id, new UploadCandidateResumeModel { FileBytes = Encoding.UTF8.GetBytes("resume bytes"), FileExtension = "pdf", FileName = "resume.pdf" });

        Assert.Null(result.ParsedFields);
        Assert.False(string.IsNullOrEmpty(result.Candidate.ResumeUrl)); // the store still succeeded
    }

    [Fact]
    public async Task UploadResume_WritesExactlyOneAuditEntryWithActionUpdate()
    {
        var service = BuildService(null);
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        using (var context = OpenTenantContext())
        {
            context.AuditEntry.RemoveRange(context.AuditEntry); // clear the Create entry
            context.SaveChanges();
        }

        await service.UploadResume(candidate.Id, new UploadCandidateResumeModel { FileBytes = Encoding.UTF8.GetBytes("resume bytes"), FileExtension = "pdf", FileName = "resume.pdf" });

        using var afterContext = OpenTenantContext();
        var entry = Assert.Single(afterContext.AuditEntry);
        Assert.Equal(AuditActionConstants.Update, entry.Action);
        Assert.Equal(candidate.Id, entry.SubjectId);
    }

    [Fact]
    public async Task UploadResume_UnknownCandidate_Throws()
    {
        var service = BuildService(null);

        await Assert.ThrowsAnyAsync<Exception>(
            () => service.UploadResume(Guid.NewGuid(), new UploadCandidateResumeModel { FileBytes = Encoding.UTF8.GetBytes("resume bytes"), FileExtension = "pdf", FileName = "resume.pdf" }));
    }
}
