using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

/// <summary>Covers CandidateNote (TIER0-CHUNK8-SPEC.md §0 Decisions 11/12/14) — append-only,
/// oldest-first ordering, AuthorUserId sourced from UserContextService.UserId, and that adding a
/// note writes no AuditEntry.</summary>
public class CandidateNoteTests : TestBase
{
    private CandidateService BuildService() => GetService<CandidateService>(
        GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());

    [Fact]
    public async Task AddNote_AttributesTheAuthorToTheSignedInCaller()
    {
        var callerId = SignInAsAdmin();
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        var note = await service.AddNote(candidate.Id, new AddCandidateNoteModel { Body = "Great communicator." });

        Assert.Equal(callerId, note.AuthorUserId);
        Assert.Equal("Great communicator.", note.Body);
        Assert.Equal(candidate.Id, note.CandidateId);
    }

    [Fact]
    public async Task AddNote_TrimsTheBody()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        var note = await service.AddNote(candidate.Id, new AddCandidateNoteModel { Body = "  Prefers remote.  " });

        Assert.Equal("Prefers remote.", note.Body);
    }

    [Fact]
    public async Task AddNote_EmptyOrWhitespaceBody_IsRejected()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        await Assert.ThrowsAnyAsync<Exception>(() => service.AddNote(candidate.Id, new AddCandidateNoteModel { Body = "   " }));
    }

    [Fact]
    public async Task AddNote_WritesNoAuditEntry()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        using (var context = OpenTenantContext())
        {
            context.AuditEntry.RemoveRange(context.AuditEntry); // clear the Create entry
            context.SaveChanges();
        }

        await service.AddNote(candidate.Id, new AddCandidateNoteModel { Body = "A note." });

        using var afterContext = OpenTenantContext();
        Assert.Empty(afterContext.AuditEntry);
    }

    [Fact]
    public async Task GetNotes_ReturnsOldestFirst()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        await service.AddNote(candidate.Id, new AddCandidateNoteModel { Body = "First." });
        await service.AddNote(candidate.Id, new AddCandidateNoteModel { Body = "Second." });
        await service.AddNote(candidate.Id, new AddCandidateNoteModel { Body = "Third." });

        var notes = (await service.GetNotes(candidate.Id)).Items;

        Assert.Equal(["First.", "Second.", "Third."], notes.Select(x => x.Body));
    }

    [Fact]
    public async Task GetNotes_OnlyReturnsNotesForTheRequestedCandidate()
    {
        var service = BuildService();
        var candidateA = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });
        var candidateB = await service.Create(new CreateCandidateModel { FirstName = "Grace", LastName = "Hopper" });

        await service.AddNote(candidateA.Id, new AddCandidateNoteModel { Body = "About Ada." });
        await service.AddNote(candidateB.Id, new AddCandidateNoteModel { Body = "About Grace." });

        var notesForA = (await service.GetNotes(candidateA.Id)).Items;

        var only = Assert.Single(notesForA);
        Assert.Equal("About Ada.", only.Body);
    }
}
