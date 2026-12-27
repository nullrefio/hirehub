using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

/// <summary>Search, card, timeline, notes, contact log and resume (MOBILE-APP-PLAN.md sections 5.2, 7.1, 7.2 and 8).</summary>
public class RecruiterCandidateServiceTests : RecruiterMobileTestBase
{
    private static readonly PermissionConstants[] RecruiterPermissions =
        [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage, PermissionConstants.EditCandidates];

    private (World World, Guid UserId) Recruiter()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(RecruiterPermissions);
        return (world, me);
    }

    private int AuditCount(Guid subjectId, AuditActionConstants action)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Count(x => x.SubjectType == AuditSubjectTypeConstants.Candidate && x.SubjectId == subjectId && x.Action == action);
    }

    // ---------- search ----------

    [Fact]
    public async Task Search_FindsByNameEmailPhoneAndTag_CaseInsensitively_PhoneIgnoringPunctuation()
    {
        Recruiter();
        var ada = SeedCandidateWith("Beatrix", "Quill", "bea@analytical.test", "(555) 010-7788", "icu", "night-shift");
        SeedCandidateWith("Grace", "Hopper", "grace@navy.test", "555-999-0000");

        Assert.Equal([ada], (await BuildCandidates().Search("quil", 1)).Items.Select(x => x.Id));
        Assert.Equal([ada], (await BuildCandidates().Search("BEATRIX QUILL", 1)).Items.Select(x => x.Id));
        Assert.Equal([ada], (await BuildCandidates().Search("analytical.test", 1)).Items.Select(x => x.Id));
        Assert.Equal([ada], (await BuildCandidates().Search("5550107788", 1)).Items.Select(x => x.Id));
        Assert.Equal([ada], (await BuildCandidates().Search("010-77", 1)).Items.Select(x => x.Id));
        Assert.Equal([ada], (await BuildCandidates().Search("icu", 1)).Items.Select(x => x.Id));
        Assert.Equal([ada], (await BuildCandidates().Search("ICU", 1)).Items.Select(x => x.Id));
        Assert.Empty((await BuildCandidates().Search("nobody", 1)).Items);
    }

    [Fact]
    public async Task Search_WithoutAQuery_ListsTheNewestFirst_AndPagesAt25()
    {
        Recruiter();
        for (var i = 0; i < 29; i++)
            SeedCandidateWith($"First{i:D2}", "Test");

        var first = await BuildCandidates().Search(null, 1);
        var second = await BuildCandidates().Search("  ", 2);

        Assert.Equal(25, first.Items.Count);
        Assert.True(first.HasMore);
        Assert.Equal(5, second.Items.Count);
        Assert.False(second.HasMore);
        Assert.Equal(2, second.Page);
        Assert.Empty(first.Items.Select(x => x.Id).Intersect(second.Items.Select(x => x.Id)));
    }

    [Fact]
    public async Task Search_ShowsUpToThreeApplicationsPerCandidate_NewestFirst()
    {
        var (world, _) = Recruiter();
        var candidate = world.CandidateId;
        var jobs = Enumerable.Range(0, 4).Select(i => SeedJob(world, title: $"Job {i}")).ToList();
        for (var i = 0; i < 4; i++)
            SeedTicketAt(world, Now.AddDays(-10 + i), jobId: jobs[i], candidateId: candidate);

        var item = Assert.Single((await BuildCandidates().Search("lovelace", 1)).Items);

        Assert.Equal(["Job 3", "Job 2", "Job 1"], item.Applications.Select(x => x.JobTitle));
    }

    [Fact]
    public async Task Search_ForACallerWithOnlyAJobGrant_FindsOnlyCandidatesOnThatJob()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions();
        var granted = SeedJob(world, title: "Granted");
        Grant(me, granted, JobRoleConstants.HiringManager);
        var visible = SeedCandidateWith("Visible", "Person");
        var hidden = SeedCandidateWith("Hidden", "Person");
        SeedCandidateWith("Orphan", "Person");
        SeedTicketAt(world, Now, jobId: granted, candidateId: visible);
        SeedTicketAt(world, Now, candidateId: hidden);

        Assert.Equal([visible], (await BuildCandidates().Search("person", 1)).Items.Select(x => x.Id));
    }

    [Fact]
    public async Task Search_NeverShowsAConfidentialJobsApplication_WithoutAccess()
    {
        var world = SeedWorld(confidentialJob: true);
        SignInAsUserWithPermissions(RecruiterPermissions);
        SeedTicketAt(world, Now);

        var item = Assert.Single((await BuildCandidates().Search("lovelace", 1)).Items);

        Assert.Empty(item.Applications);
    }

    [Fact]
    public async Task Search_AuditsAListView_OnPageOneOnly()
    {
        Recruiter();
        SeedCandidateWith("Ada", "Lovelace");

        await BuildCandidates().Search("ada", 1);
        await BuildCandidates().Search("ada", 2);

        Assert.Equal(1, AuditCount(Guid.Empty, AuditActionConstants.ListView));
    }

    // ---------- card ----------

    [Fact]
    public async Task Get_ReturnsHeaderApplicationsNotesAndResumeInfo_AndWritesAViewAuditEntry()
    {
        var (world, me) = Recruiter();
        var reasonId = SeedOutcomeReason(StageKindConstants.Rejected, "Not qualified");
        SeedCandidateResume(world.CandidateId, "ada.pdf");
        SeedTicketAt(world, Now);
        SeedNote(world.CandidateId, me, "Strong phone screen", Now.AddHours(-3));
        SeedNote(world.CandidateId, me, "Call: Connected", Now.AddHours(-1), CandidateNoteKindConstants.Call, CandidateContactOutcomeConstants.Connected);

        var card = await BuildCandidates().Get(world.CandidateId);

        Assert.Equal("Ada Lovelace", card.FullName);
        Assert.Equal("Staff Nurse", Assert.Single(card.Applications).JobTitle);
        Assert.True(card.Resume.HasResume);
        Assert.Equal("ada.pdf", card.Resume.FileName);
        Assert.Equal("application/pdf", card.Resume.ContentType);
        Assert.Equal(2, card.NotesTotal);
        Assert.Equal(CandidateNoteKindConstants.Call, card.Notes[0].Kind);
        Assert.Equal("Test User", card.Notes[0].AuthorName);
        Assert.Equal(card.Notes[0].CreatedAt, card.LastContactAt);
        Assert.Contains(card.RejectReasons, x => x.Id == reasonId);
        Assert.Equal(1, AuditCount(world.CandidateId, AuditActionConstants.View));
    }

    [Fact]
    public async Task Get_ACandidateWithoutAResumeOrNotes_HasEmptyDefaults()
    {
        var (world, _) = Recruiter();

        var card = await BuildCandidates().Get(world.CandidateId);

        Assert.False(card.Resume.HasResume);
        Assert.Null(card.Resume.FileName);
        Assert.Empty(card.Notes);
        Assert.Null(card.LastContactAt);
        Assert.Empty(card.Applications);
    }

    [Fact]
    public async Task Get_UnknownCandidate_Is404_AndACandidateOutsideMyJobsIsToo()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions();
        var granted = SeedJob(world, title: "Granted");
        Grant(me, granted, JobRoleConstants.Interviewer);
        SeedTicketAt(world, Now);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildCandidates().Get(Guid.NewGuid()));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildCandidates().Get(world.CandidateId));
    }

    // ---------- timeline ----------

    [Fact]
    public async Task Timeline_MergesTransitionsNotesContactLogsEmailsAndMessages_NewestFirst_WithTheCreatedEntryLast()
    {
        var (world, me) = Recruiter();
        SetCandidateCreated(world.CandidateId, Now.AddDays(-6));
        var ticketId = SeedTicketAt(world, Now.AddDays(-5));
        SeedTransition(ticketId, null, world.ActiveStageId, Now.AddDays(-5));
        SeedTransition(ticketId, world.ActiveStageId, world.NoTargetStageId, Now.AddDays(-4), actor: me, note: "Good call");
        SeedNote(world.CandidateId, me, "Prefers nights", Now.AddDays(-3));
        SeedNote(world.CandidateId, me, "Call: Voicemail", Now.AddDays(-2), CandidateNoteKindConstants.Call, CandidateContactOutcomeConstants.Voicemail);
        using (var context = OpenTenantContext())
        {
            context.TicketEmail.Add(new TenantEntity.TicketEmail { TicketId = ticketId, ToEmail = "ada@example.com", Body = "See you Thursday", Subject = "Interview invite", SentAt = Now.AddDays(-1), SentByUserId = me });
            context.SaveChanges();
        }

        var conversation = SeedConversation(ticketId, "ada@example.com", me);
        SeedMessage(conversation, "ada@example.com", null, "Thursday works", Now.AddHours(-2));

        var timeline = await BuildCandidates().GetTimeline(world.CandidateId, 1);

        Assert.Equal(
        [
            RecruiterTimelineKindConstants.MessageFromCandidate, RecruiterTimelineKindConstants.EmailSent, RecruiterTimelineKindConstants.Call,
            RecruiterTimelineKindConstants.Note, RecruiterTimelineKindConstants.StageChanged, RecruiterTimelineKindConstants.Applied,
            RecruiterTimelineKindConstants.Created,
        ], timeline.Items.Select(x => x.Kind));
        Assert.False(timeline.HasMore);
        Assert.Equal("Thursday works", timeline.Items[0].Detail);
        Assert.Equal("Call: Voicemail", timeline.Items[2].Title);
        Assert.Null(timeline.Items[2].Detail);
        Assert.Equal("Prefers nights", timeline.Items[3].Detail);
        Assert.Equal("Test User", timeline.Items[4].ActorName);
        Assert.Equal("Good call", timeline.Items[4].Detail);
        Assert.Equal("Staff Nurse", timeline.Items[4].JobTitle);
    }

    [Fact]
    public async Task Timeline_PagesAt25_AndAnythingBeyondTheDepthLimitIsEmpty()
    {
        var (world, me) = Recruiter();
        SetCandidateCreated(world.CandidateId, Now.AddDays(-6));
        for (var i = 0; i < 30; i++)
            SeedNote(world.CandidateId, me, $"note {i}", Now.AddMinutes(-i));

        var first = await BuildCandidates().GetTimeline(world.CandidateId, 1);
        var second = await BuildCandidates().GetTimeline(world.CandidateId, 2);
        var deep = await BuildCandidates().GetTimeline(world.CandidateId, RecruiterCandidateService.MaxTimelinePage + 1);

        Assert.Equal(25, first.Items.Count);
        Assert.True(first.HasMore);
        Assert.Equal("note 0", first.Items[0].Detail);
        Assert.Equal(6, second.Items.Count);
        Assert.Equal(RecruiterTimelineKindConstants.Created, second.Items[^1].Kind);
        Assert.False(second.HasMore);
        Assert.Empty(deep.Items);
    }

    [Fact]
    public async Task Timeline_ShowsAMessagesTextOnlyToAParticipantOfThatConversation()
    {
        var (world, me) = Recruiter();
        var ticketId = SeedTicketAt(world, Now.AddDays(-1));
        var other = SeedUser("Olive");
        var private_ = SeedConversation(ticketId, "ada@example.com", other);
        SeedMessage(private_, "ada@example.com", null, "Private words", Now.AddHours(-2));
        var mine = SeedConversation(ticketId, "ada@example.com", me);
        SeedMessage(mine, "ada@example.com", null, "Shared words", Now.AddHours(-1));

        var items = (await BuildCandidates().GetTimeline(world.CandidateId, 1)).Items.Where(x => x.Kind == RecruiterTimelineKindConstants.MessageFromCandidate).ToList();

        Assert.Equal("Shared words", items[0].Detail);
        Assert.Null(items[1].Detail);
    }

    [Fact]
    public async Task Timeline_LeavesOutAConfidentialJobsEvents_WithoutAccess()
    {
        var world = SeedWorld(confidentialJob: true);
        SignInAsUserWithPermissions(RecruiterPermissions);
        var ticketId = SeedTicketAt(world, Now.AddDays(-1));
        SeedTransition(ticketId, null, world.ActiveStageId, Now.AddDays(-1));

        var timeline = await BuildCandidates().GetTimeline(world.CandidateId, 1);

        Assert.DoesNotContain(timeline.Items, x => x.Kind == RecruiterTimelineKindConstants.Applied);
    }

    [Fact]
    public async Task Timeline_UnknownCandidate_Is404()
    {
        Recruiter();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildCandidates().GetTimeline(Guid.NewGuid(), 1));
    }

    // ---------- notes and contact log ----------

    [Fact]
    public async Task AddNote_StoresATrimmedNoteOfKindNote_ForTheCaller()
    {
        var (world, me) = Recruiter();

        var note = await BuildCandidates().AddNote(world.CandidateId, new MobileAddNoteModel { Body = "  Call back Friday  " });

        Assert.Equal(CandidateNoteKindConstants.Note, note.Kind);
        Assert.Equal("Call back Friday", note.Body);
        Assert.Equal(me, note.AuthorUserId);
        Assert.Null(note.Outcome);
        using var context = OpenTenantContext();
        var stored = context.CandidateNote.Single(x => x.CandidateId == world.CandidateId);
        Assert.Equal(CandidateNoteKindConstants.Note, stored.Kind);
    }

    [Fact]
    public async Task AddNote_StoresAVoiceNote_WithKindVoiceNote_AndRejectsAKindThatIsNotANote()
    {
        var (world, _) = Recruiter();

        var note = await BuildCandidates().AddNote(world.CandidateId, new MobileAddNoteModel { Body = " Prefers nights ", Kind = CandidateNoteKindConstants.VoiceNote });

        Assert.Equal(CandidateNoteKindConstants.VoiceNote, note.Kind);
        Assert.Equal("Prefers nights", note.Body);
        using var context = OpenTenantContext();
        Assert.Equal(CandidateNoteKindConstants.VoiceNote, context.CandidateNote.Single(x => x.CandidateId == world.CandidateId).Kind);
        Assert.ThrowsAny<Exception>(() => BuildCandidates().AddNote(world.CandidateId, new MobileAddNoteModel { Body = "x", Kind = CandidateNoteKindConstants.Call }).GetAwaiter().GetResult());
    }

    [Fact]
    public async Task AddNote_RejectsABlankOrTooLongBody_AndAnUnknownCandidateIs404()
    {
        var (world, _) = Recruiter();

        Assert.ThrowsAny<Exception>(() => BuildCandidates().AddNote(world.CandidateId, new MobileAddNoteModel { Body = "   " }).GetAwaiter().GetResult());
        Assert.ThrowsAny<Exception>(() => BuildCandidates().AddNote(world.CandidateId, new MobileAddNoteModel { Body = new string('x', MobileAddNoteModel.MaxBodyLength + 1) }).GetAwaiter().GetResult());
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildCandidates().AddNote(Guid.NewGuid(), new MobileAddNoteModel { Body = "hi" }));
    }

    [Fact]
    public async Task LogContact_StoresKindOutcomeAndDuration_WithADefaultBodyWhenNoNoteIsGiven()
    {
        var (world, _) = Recruiter();

        var call = await BuildCandidates().LogContact(world.CandidateId, new MobileContactLogModel
        {
            Kind = CandidateNoteKindConstants.Call, Outcome = CandidateContactOutcomeConstants.Connected, DurationSeconds = 240,
        });
        var text = await BuildCandidates().LogContact(world.CandidateId, new MobileContactLogModel
        {
            Kind = CandidateNoteKindConstants.Text, Outcome = CandidateContactOutcomeConstants.Texted, Note = " Sent the schedule ",
        });

        Assert.Equal("Call: Connected", call.Body);
        Assert.Equal(240, call.DurationSeconds);
        Assert.Equal(CandidateContactOutcomeConstants.Connected, call.Outcome);
        Assert.Equal("Sent the schedule", text.Body);
        Assert.Equal(CandidateNoteKindConstants.Text, text.Kind);
        var card = await BuildCandidates().Get(world.CandidateId);
        Assert.NotNull(card.LastContactAt);
    }

    [Fact]
    public async Task LogContact_RejectsANoteKindANegativeDurationAndAnUnknownCandidate()
    {
        var (world, _) = Recruiter();

        Assert.ThrowsAny<Exception>(() => BuildCandidates().LogContact(world.CandidateId, new MobileContactLogModel
            { Kind = CandidateNoteKindConstants.Note, Outcome = CandidateContactOutcomeConstants.Connected }).GetAwaiter().GetResult());
        Assert.ThrowsAny<Exception>(() => BuildCandidates().LogContact(world.CandidateId, new MobileContactLogModel
            { Kind = CandidateNoteKindConstants.Call, Outcome = CandidateContactOutcomeConstants.Connected, DurationSeconds = -1 }).GetAwaiter().GetResult());
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildCandidates().LogContact(Guid.NewGuid(), new MobileContactLogModel
            { Kind = CandidateNoteKindConstants.Call, Outcome = CandidateContactOutcomeConstants.NoAnswer }));
    }

    [Fact]
    public void ANoteWrittenWithoutAKind_DefaultsToNote()
    {
        var world = SeedWorld();
        using var context = OpenTenantContext();
        var note = new TenantEntity.CandidateNote { CandidateId = world.CandidateId, AuthorUserId = Guid.NewGuid(), Body = "web note" };
        context.CandidateNote.Add(note);
        context.SaveChanges();

        Assert.Equal(CandidateNoteKindConstants.Note, context.CandidateNote.AsNoTracking().Single(x => x.Id == note.Id).Kind);
        Assert.Null(note.Outcome);
        Assert.Null(note.DurationSeconds);
    }

    // ---------- resume ----------

    [Fact]
    public async Task GetResume_ReturnsTheFile_AndWritesAViewAuditEntry()
    {
        var (world, _) = Recruiter();
        SeedCandidateResume(world.CandidateId, "ada.pdf");

        var file = await BuildCandidates().GetResume(world.CandidateId);

        Assert.Equal([1, 2, 3], file.Content);
        Assert.Equal("application/pdf", file.ContentType);
        Assert.Equal("ada.pdf", file.FileName);
        Assert.Equal(1, AuditCount(world.CandidateId, AuditActionConstants.View));
    }

    [Fact]
    public async Task GetResume_WithoutAResume_AMissingFile_OrAnUnknownCandidate_Is404_AndWritesNoAudit()
    {
        var (world, _) = Recruiter();
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildCandidates().GetResume(world.CandidateId));

        using (var context = OpenTenantContext())
        {
            var candidate = context.Candidate.Single(x => x.Id == world.CandidateId);
            candidate.ResumeUrl = "missing-key";
            candidate.ResumeFileName = "gone.pdf";
            context.SaveChanges();
        }

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildCandidates().GetResume(world.CandidateId));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildCandidates().GetResume(Guid.NewGuid()));
        Assert.Equal(0, AuditCount(world.CandidateId, AuditActionConstants.View));
    }

    [Fact]
    public async Task GetResume_OfACandidateOutsideMyJobs_Is404()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions();
        Grant(me, SeedJob(world, title: "Granted"), JobRoleConstants.Interviewer);
        SeedCandidateResume(world.CandidateId, "ada.pdf");
        SeedTicketAt(world, Now);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildCandidates().GetResume(world.CandidateId));
    }

    // ---------- isolation ----------

    [Fact]
    public async Task Search_NeverSeesAnotherTenantsCandidates()
    {
        Recruiter();
        var mine = SeedCandidateWith("Shared", "Name");

        var otherTenantId = Guid.NewGuid();
        var otherOptions = new DbContextOptionsBuilder<TenantDataContextType>().UseInMemoryDatabase($"other-{otherTenantId:N}").Options;
        using (var other = TenantDataContextType.Create(otherOptions, otherTenantId))
        {
            other.Database.EnsureCreated();
            other.Candidate.Add(new TenantEntity.Candidate { FirstName = "Shared", LastName = "Name" });
            other.SaveChanges();
        }

        Assert.Equal([mine], (await BuildCandidates().Search("shared", 1)).Items.Select(x => x.Id));
    }

    private void SetCandidateCreated(Guid candidateId, DateTime at)
    {
        using var context = OpenTenantContext();
        var candidate = context.Candidate.Single(x => x.Id == candidateId);
        candidate.GetType().GetProperty("CreatedTimestamp")!.SetValue(candidate, at);
        context.SaveChanges();
    }

    private void SeedCandidateResume(Guid candidateId, string fileName)
    {
        var key = ResumeStorage.Store([1, 2, 3], "application/pdf").GetAwaiter().GetResult();
        using var context = OpenTenantContext();
        var candidate = context.Candidate.Single(x => x.Id == candidateId);
        candidate.ResumeUrl = key;
        candidate.ResumeFileName = fileName;
        context.SaveChanges();
    }
}
