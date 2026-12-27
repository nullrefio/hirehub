using Microsoft.Extensions.Configuration;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Message.Models;
using Nullref.HireHub.Services.Core.Features.Message.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Email.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Message.Services;

/// <summary>
/// Recruiter &lt;-&gt; candidate messaging, both sides: MessageService (recruiter, identity =
/// UserContextService.UserId) and CandidateMessageService (candidate hub session, identity =
/// ICandidateContextService), which share one ConversationEngine. Modelled on northwindtherapy's
/// MessageServiceTests and CandidateHubServiceTests. "Another tenant" is not modelled here: the
/// candidate service fails closed on a session for a different tenant than the ambient one, which
/// is covered directly.
/// </summary>
public class MessageServiceTests : TestBase
{
    private const string BaseUrl = "https://careers.example.com";
    private const string Slug = "acme";
    private const string Jane = "jane@example.com";

    private readonly FakeEmailSender _emailSender = new();
    private CandidateContextService _candidate = new();

    public MessageServiceTests()
    {
        SignInAsCandidate(Jane);

        using var admin = OpenAdminContext();
        admin.Tenant.Add(new AdminEntity.Tenant(TenantId) { Name = "Acme Test Co", Slug = Slug, IsCreated = true });
        admin.SaveChanges();

        using var context = OpenTenantContext();
        context.Company.Add(new TenantEntity.Company { Name = "Acme Test Co" });
        context.SaveChanges();
    }

    // ---------- builders ----------

    private static IConfiguration Config(string? baseUrl = BaseUrl)
        => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["PublicSiteBaseUrl"] = baseUrl }).Build();

    private MessageService Staff(IEmailSender? emailSender = null, string? baseUrl = BaseUrl)
        => GetService<MessageService>(GetJobAuthorizationService(), OpenAdminContext(), emailSender ?? _emailSender, Config(baseUrl));

    private CandidateMessageService Candidate() => GetService<CandidateMessageService>(_candidate);

    private void SignInAsCandidate(string? email, string slug = Slug)
        => _candidate = new CandidateContextService { Email = email, TenantId = TenantId, Slug = slug };

    /// <summary>A plain recruiter (view/edit candidates, nothing else) — and signs in as them.</summary>
    private Guid NewRecruiter()
        => SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates);

    private sealed record Applied(Guid CandidateId, Guid JobId, Guid TicketId);

    private Applied SeedApplication(
        string? email = Jane,
        string jobTitle = "Staff Engineer",
        Guid? jobRecruiter = null,
        Guid? assignedTo = null,
        bool confidential = false,
        string firstName = "Jane")
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var stageId = context.PipelineStage.Where(x => x.Kind == StageKindConstants.Active).OrderBy(x => x.Ordinal).First().Id;

        var candidate = new TenantEntity.Candidate { FirstName = firstName, LastName = "Test", Email = email };
        var job = new TenantEntity.Job { Title = jobTitle, PipelineId = pipelineId, RecruiterUserId = jobRecruiter, IsConfidential = confidential };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        var ticket = new TenantEntity.Ticket
        {
            Title = "t",
            CandidateId = candidate.Id,
            JobId = job.Id,
            CurrentStageId = stageId,
            AssignedToUserId = assignedTo,
            PortalToken = Guid.NewGuid().ToString("N"),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();
        return new Applied(candidate.Id, job.Id, ticket.Id);
    }

    private static CreateConversationModel Start(Guid ticketId, string body = "Hello", string? subject = null)
        => new() { TicketId = ticketId, Body = body, Subject = subject };

    /// <summary>The recruiter (signed in) starts a conversation with the ticket's candidate.</summary>
    private async Task<ConversationModel> StaffStarts(Applied application, string body = "Hello Jane")
        => await Staff().CreateConversation(Start(application.TicketId, body));

    private int PartyCount()
    {
        using var context = OpenTenantContext();
        return context.Party.Count();
    }

    // ---------- starting a conversation ----------

    [Fact]
    public async Task Staff_CreateConversation_StartsAThreadWithTheCandidateAndAnOpeningMessage()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);

        var conversation = await StaffStarts(application, "Hello Jane");

        Assert.Equal(application.TicketId, conversation.TicketId);
        Assert.Equal("Staff Engineer", conversation.Subject);
        Assert.Equal("Staff Engineer", conversation.JobTitle);
        Assert.Equal("Hello Jane", conversation.LastMessagePreview);
        var message = Assert.Single(conversation.Messages);
        Assert.Equal("Hello Jane", message.Body);
        Assert.True(message.IsMine);
        Assert.True(message.CanDelete);
        Assert.Equal(2, conversation.Participants.Count);

        var self = conversation.Participants[0];
        Assert.True(self.IsSelf);
        Assert.Equal(MessagePartyTypeConstants.Staff, self.PartyType);
        Assert.NotNull(self.Email);
        var peer = conversation.Participants[1];
        Assert.False(peer.IsSelf);
        Assert.Equal(MessagePartyTypeConstants.Candidate, peer.PartyType);
        Assert.Equal("Jane Test", peer.DisplayName);
        Assert.Equal(application.CandidateId, peer.CandidateId);
        Assert.Null(peer.Email); // an address is only ever the caller's own
    }

    [Fact]
    public async Task Staff_CreateConversation_UsesTheGivenSubjectOverTheJobTitle()
    {
        NewRecruiter();
        var application = SeedApplication();

        var conversation = await Staff().CreateConversation(Start(application.TicketId, subject: "Quick question about your availability"));

        Assert.Equal("Quick question about your availability", conversation.Subject);
        Assert.Equal("Staff Engineer", conversation.JobTitle);
    }

    [Fact]
    public async Task Candidate_CreateConversation_StartsAThreadWithTheTicketsRecruiter()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);

        var conversation = await Candidate().CreateConversation(Start(application.TicketId, "Hi, is the role still open?"));

        Assert.Equal(application.TicketId, conversation.TicketId);
        Assert.Equal("Staff Engineer", conversation.Subject);
        Assert.Equal("Hi, is the role still open?", Assert.Single(conversation.Messages).Body);
        var self = conversation.Participants[0];
        Assert.True(self.IsSelf);
        Assert.Equal(MessagePartyTypeConstants.Candidate, self.PartyType);
        Assert.Equal(Jane, self.Email);
        var peer = conversation.Participants[1];
        Assert.Equal(MessagePartyTypeConstants.Staff, peer.PartyType);
        Assert.Null(peer.CandidateId);
        Assert.Null(peer.Email);

        // The recruiter sees it too, with the candidate linked to their profile.
        SignInAs(recruiter);
        var theirs = await Staff().GetConversation(conversation.ConversationId);
        Assert.Equal(application.CandidateId, theirs.Participants.Single(x => x.PartyType == MessagePartyTypeConstants.Candidate).CandidateId);
        Assert.False(theirs.Messages.Single().IsMine);
    }

    [Fact]
    public async Task Candidate_CreateConversation_PrefersTheAssignedRecruiterOverTheJobRecruiter()
    {
        var jobRecruiter = NewRecruiter();
        var assignee = NewRecruiter();
        var application = SeedApplication(jobRecruiter: jobRecruiter, assignedTo: assignee);

        var conversation = await Candidate().CreateConversation(Start(application.TicketId));

        SignInAs(assignee);
        Assert.Contains((await Staff().GetConversations(null, false)).Items, x => x.ConversationId == conversation.ConversationId);
        SignInAs(jobRecruiter);
        Assert.Empty((await Staff().GetConversations(null, false)).Items);
    }

    [Fact]
    public async Task Candidate_CreateConversation_FallsBackToTheJobRecruiterWhenTheAssigneeIsInactive()
    {
        var jobRecruiter = NewRecruiter();
        var assignee = NewRecruiter();
        using (var context = OpenTenantContext())
        {
            context.UserAccount.Single(x => x.UserId == assignee).IsActive = false;
            context.SaveChanges();
        }

        var application = SeedApplication(jobRecruiter: jobRecruiter, assignedTo: assignee);

        var conversation = await Candidate().CreateConversation(Start(application.TicketId));

        SignInAs(jobRecruiter);
        Assert.Contains((await Staff().GetConversations(null, false)).Items, x => x.ConversationId == conversation.ConversationId);
    }

    [Fact]
    public async Task Candidate_CreateConversation_WithNoRecruiterAvailable_IsAValidationError()
    {
        var application = SeedApplication(jobRecruiter: null, assignedTo: null);

        var ex = await Assert.ThrowsAsync<RequestValidationException>(() => Candidate().CreateConversation(Start(application.TicketId)));

        Assert.Contains("No recruiter is available for this application yet.", ex.Errors.SelectMany(x => x.Value).Select(x => x.Message));
    }

    [Fact]
    public async Task Candidate_CreateConversation_WithAnInactiveOnlyRecruiter_IsAValidationError()
    {
        var recruiter = NewRecruiter();
        using (var context = OpenTenantContext())
        {
            context.UserAccount.Single(x => x.UserId == recruiter).IsActive = false;
            context.SaveChanges();
        }

        var application = SeedApplication(jobRecruiter: recruiter);

        await Assert.ThrowsAsync<RequestValidationException>(() => Candidate().CreateConversation(Start(application.TicketId)));
        Assert.Equal(0, PartyCount()); // nothing was created on the way
    }

    [Fact]
    public async Task Candidate_CreateConversation_OnSomeoneElsesTicket_IsNotFound()
    {
        var recruiter = NewRecruiter();
        var johns = SeedApplication("john@example.com", jobRecruiter: recruiter, firstName: "John");

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Candidate().CreateConversation(Start(johns.TicketId)));
        Assert.Equal(0, PartyCount());
    }

    [Fact]
    public async Task Candidate_CreateConversation_MatchesTheSessionEmailCaseInsensitively()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication("Jane@Example.com", jobRecruiter: recruiter);
        SignInAsCandidate("  JANE@example.COM ");

        var conversation = await Candidate().CreateConversation(Start(application.TicketId));

        Assert.Equal(Jane, conversation.Participants.Single(x => x.IsSelf).Email); // stored trimmed and lower-cased
        using var context = OpenTenantContext();
        Assert.Equal(Jane, context.Party.Single(x => x.CandidateEmail != null).CandidateEmail);
    }

    [Fact]
    public async Task CreateConversation_UnknownTicket_IsNotFound_OnBothSides()
    {
        NewRecruiter();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Staff().CreateConversation(Start(Guid.NewGuid())));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Candidate().CreateConversation(Start(Guid.NewGuid())));
    }

    [Fact]
    public async Task Staff_CreateConversation_ForACandidateWithNoEmail_IsAValidationError()
    {
        NewRecruiter();
        var application = SeedApplication(email: null);

        await Assert.ThrowsAsync<RequestValidationException>(() => Staff().CreateConversation(Start(application.TicketId)));
        Assert.Equal(0, PartyCount());
    }

    [Fact]
    public async Task CreateConversation_RejectsAnInvalidModel()
    {
        NewRecruiter();
        var application = SeedApplication();

        await Assert.ThrowsAsync<RequestValidationException>(() => Staff().CreateConversation(Start(application.TicketId, "   ")));
        await Assert.ThrowsAsync<RequestValidationException>(() => Staff().CreateConversation(Start(application.TicketId, new string('x', 10001))));
        await Assert.ThrowsAsync<RequestValidationException>(() => Staff().CreateConversation(Start(Guid.Empty)));
        await Assert.ThrowsAsync<RequestValidationException>(() => Candidate().CreateConversation(Start(application.TicketId, "")));
    }

    // ---------- one thread per ticket per pair ----------

    [Fact]
    public async Task CreateConversation_ForATicketThatAlreadyHasAThreadBetweenTheSamePair_PostsIntoIt()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);

        var first = await StaffStarts(application, "First");
        var second = await StaffStarts(application, "Second");
        var fromCandidate = await Candidate().CreateConversation(Start(application.TicketId, "Third, from the candidate"));

        Assert.Equal(first.ConversationId, second.ConversationId);
        Assert.Equal(first.ConversationId, fromCandidate.ConversationId);
        Assert.Equal(["First", "Second", "Third, from the candidate"], fromCandidate.Messages.Select(x => x.Body).ToArray());
        Assert.Equal("Third, from the candidate", fromCandidate.LastMessagePreview);
        using var context = OpenTenantContext();
        Assert.Equal(1, context.Conversation.Count());
        Assert.Equal(2, context.ConversationParticipant.Count());
    }

    [Fact]
    public async Task CreateConversation_ForADifferentTicket_StartsASeparateThread()
    {
        var recruiter = NewRecruiter();
        var one = SeedApplication(jobRecruiter: recruiter, jobTitle: "Job One");
        var two = SeedApplication(jobRecruiter: recruiter, jobTitle: "Job Two");

        var first = await StaffStarts(one);
        var second = await StaffStarts(two);

        Assert.NotEqual(first.ConversationId, second.ConversationId);
        Assert.Equal("Job One", first.Subject);
        Assert.Equal("Job Two", second.Subject);
        Assert.Equal(2, (await Staff().GetConversations(null, false)).Items.Count);
        Assert.Equal(second.ConversationId, (await Staff().GetConversations(two.TicketId, false)).Items.Single().ConversationId);
    }

    [Fact]
    public async Task ATicketWithTwoRecruiters_GetsOneThreadEach_AndEachThreadHasExactlyOneRecruiter()
    {
        var recruiterA = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiterA);
        var conversationA = await StaffStarts(application, "From A");

        var recruiterB = NewRecruiter();
        var conversationB = await StaffStarts(application, "From B");

        Assert.NotEqual(conversationA.ConversationId, conversationB.ConversationId);
        foreach (var conversation in new[] { conversationA, conversationB })
        {
            Assert.Equal(1, conversation.Participants.Count(x => x.PartyType == MessagePartyTypeConstants.Staff));
            Assert.Equal(1, conversation.Participants.Count(x => x.PartyType == MessagePartyTypeConstants.Candidate));
        }

        // B can neither read nor write A's thread; the candidate is in both.
        await Assert.ThrowsAsync<ForbiddenException>(() => Staff().GetConversation(conversationA.ConversationId));
        await Assert.ThrowsAsync<ForbiddenException>(() => Staff().PostMessage(conversationA.ConversationId, new CreateMessageModel { Body = "Let me in" }));
        SignInAs(recruiterA);
        await Assert.ThrowsAsync<ForbiddenException>(() => Staff().GetConversation(conversationB.ConversationId));
        Assert.Equal(2, (await Candidate().GetConversations(null, false)).Items.Count);
    }

    [Fact]
    public async Task ARecruiterAndCandidateGetOnePartyEachNoMatterHowOftenTheyMessage()
    {
        var recruiter = NewRecruiter();
        var one = SeedApplication(jobRecruiter: recruiter, jobTitle: "Job One");
        var two = SeedApplication(jobRecruiter: recruiter, jobTitle: "Job Two");

        await StaffStarts(one);
        await StaffStarts(two);
        await Candidate().CreateConversation(Start(one.TicketId));

        using var context = OpenTenantContext();
        Assert.Equal(1, context.Party.Count(x => x.StaffUserId == recruiter));
        Assert.Equal(1, context.Party.Count(x => x.CandidateEmail == Jane));
        Assert.Equal(2, context.Party.Count());
    }

    // ---------- replying, unread, read ----------

    [Fact]
    public async Task PostMessage_AppendsAndBumpsThePreviewAndTimestamp_ForBothSides()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application, "Hello Jane");

        var reply = await Candidate().PostMessage(started.ConversationId, new CreateMessageModel { Body = "  Hi! Yes, I'm interested.  " });

        Assert.Equal("Hi! Yes, I'm interested.", reply.Body); // trimmed
        Assert.True(reply.IsMine);
        Assert.Equal("Jane Test", reply.SenderDisplayName);

        var candidateView = await Candidate().GetConversation(started.ConversationId);
        Assert.Equal(["Hello Jane", "Hi! Yes, I'm interested."], candidateView.Messages.Select(x => x.Body).ToArray());
        Assert.Equal("Hi! Yes, I'm interested.", candidateView.LastMessagePreview);
        Assert.True(candidateView.LastMessageTimestamp >= started.LastMessageTimestamp);
        Assert.Equal([false, true], candidateView.Messages.Select(x => x.IsMine).ToArray());

        // The recruiter's own reply, then their view: the flags flip.
        SignInAs(recruiter);
        await Staff().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Great, when are you free?" });
        var recruiterView = await Staff().GetConversation(started.ConversationId);
        Assert.Equal([true, false, true], recruiterView.Messages.Select(x => x.IsMine).ToArray());
        Assert.Equal([true, false, true], recruiterView.Messages.Select(x => x.CanDelete).ToArray());
        Assert.Equal("Jane Test", recruiterView.Messages[1].SenderDisplayName);
    }

    [Fact]
    public async Task ThePreviewIsASingleLineCutToTheColumnLength()
    {
        NewRecruiter();
        var application = SeedApplication();

        var multiLine = await StaffStarts(application, "line one\r\n\r\nline   two");
        Assert.Equal("line one line two", multiLine.LastMessagePreview);

        var longBody = new string('a', 500);
        var afterLong = await Staff().PostMessage(multiLine.ConversationId, new CreateMessageModel { Body = longBody });
        Assert.Equal(longBody, afterLong.Body); // the message itself is never cut
        Assert.Equal(200, (await Staff().GetConversation(multiLine.ConversationId)).LastMessagePreview!.Length);
    }

    [Fact]
    public async Task UnreadCounts_LandOnTheOtherSide()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application, "One");
        await Staff().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Two" });

        Assert.Equal(0, (await Staff().GetConversations(null, false)).Items.Single().UnreadCount);
        Assert.Equal(0, (await Staff().GetUnreadCount()).Count);
        Assert.Equal(2, (await Candidate().GetConversations(null, false)).Items.Single().UnreadCount);
        Assert.Equal(2, (await Candidate().GetUnreadCount()).Count);

        await Candidate().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Reply" });

        // Posting is reading your own message, so the candidate's count clears the moment they reply
        // only for what was already older than their reply's own read stamp.
        Assert.Equal(0, (await Candidate().GetUnreadCount()).Count);
        Assert.Equal(1, (await Staff().GetUnreadCount()).Count);
        Assert.Equal(1, (await Staff().GetConversations(null, false)).Items.Single().UnreadCount);
    }

    [Fact]
    public async Task MarkRead_ClearsTheCallersUnreadCount_AndOnlyTheirs()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application);
        await Candidate().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Reply" });
        Assert.Equal(1, (await Staff().GetUnreadCount()).Count);
        Assert.Equal(0, (await Candidate().GetUnreadCount()).Count); // replying read "Hello Jane"

        var afterRead = await Staff().MarkRead(started.ConversationId);

        Assert.Equal(0, (await Staff().GetUnreadCount()).Count);
        Assert.Equal(0, (await Candidate().GetUnreadCount()).Count);
        Assert.NotNull(afterRead.Participants.Single(x => x.IsSelf).LastReadTimestamp);

        // The recruiter writes again: the candidate has one unread, and reading it leaves the recruiter's count alone.
        await Staff().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Again" });
        Assert.Equal(1, (await Candidate().GetUnreadCount()).Count);
        Assert.Equal(0, (await Staff().GetUnreadCount()).Count);

        await Candidate().MarkRead(started.ConversationId);
        Assert.Equal(0, (await Candidate().GetUnreadCount()).Count);
        Assert.Equal(0, (await Staff().GetUnreadCount()).Count);
    }

    [Fact]
    public async Task GetConversation_DoesNotMarkItRead()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application);

        await Candidate().GetConversation(started.ConversationId);

        Assert.Equal(1, (await Candidate().GetUnreadCount()).Count);
    }

    [Fact]
    public async Task MessagesDeletedByTheirAuthorNoLongerCountAsUnread()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application, "One");
        var second = await Staff().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Two" });
        Assert.Equal(2, (await Candidate().GetUnreadCount()).Count);

        await Staff().Delete(second.MessageId);

        Assert.Equal(1, (await Candidate().GetUnreadCount()).Count);
    }

    // ---------- archive ----------

    [Fact]
    public async Task Archive_IsPerParticipant_HidesFromTheDefaultListAndMutesTheUnreadBadge()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application);
        await Candidate().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Reply" });

        var archived = await Staff().Archive(started.ConversationId, true);

        Assert.True(archived.IsArchived);
        Assert.True(archived.Participants.Single(x => x.IsSelf).IsArchived);
        Assert.False(archived.Participants.Single(x => !x.IsSelf).IsArchived);
        Assert.Empty((await Staff().GetConversations(null, false)).Items);
        var withArchived = Assert.Single((await Staff().GetConversations(null, true)).Items);
        Assert.True(withArchived.IsArchived);
        Assert.Equal(0, (await Staff().GetUnreadCount()).Count); // muted

        // The candidate never archived it.
        var theirs = Assert.Single((await Candidate().GetConversations(null, false)).Items);
        Assert.False(theirs.IsArchived);

        var restored = await Staff().Archive(started.ConversationId, false);
        Assert.False(restored.IsArchived);
        Assert.Single((await Staff().GetConversations(null, false)).Items);
        Assert.Equal(1, (await Staff().GetUnreadCount()).Count);
    }

    [Fact]
    public async Task PostingIntoAnArchivedConversation_RestoresItForThePoster()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application);
        await Candidate().Archive(started.ConversationId, true);
        Assert.Empty((await Candidate().GetConversations(null, false)).Items);

        await Candidate().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Actually, one more thing" });

        Assert.Single((await Candidate().GetConversations(null, false)).Items);
    }

    // ---------- delete ----------

    [Fact]
    public async Task Delete_IsSoftAndAuthorOnly_AndRecomputesTheLastMessage()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application, "First");
        var second = await Candidate().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Second" });
        var third = await Staff().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Third" });

        // Not the author: refused, and nothing changes.
        await Assert.ThrowsAsync<ForbiddenException>(() => Candidate().Delete(third.MessageId));
        await Assert.ThrowsAsync<ForbiddenException>(() => Staff().Delete(second.MessageId));
        Assert.Equal(3, (await Staff().GetConversation(started.ConversationId)).Messages.Count);

        // The author deletes the newest message: the thread's preview falls back to the one before it.
        await Staff().Delete(third.MessageId);
        var afterDelete = await Staff().GetConversation(started.ConversationId);
        Assert.Equal(["First", "Second"], afterDelete.Messages.Select(x => x.Body).ToArray());
        Assert.Equal("Second", afterDelete.LastMessagePreview);
        Assert.Equal(second.SentTimestamp, afterDelete.LastMessageTimestamp);

        // Soft: the row is still there.
        using (var context = OpenTenantContext())
            Assert.True(context.Message.Single(x => x.Id == third.MessageId).IsDeleted);

        // Deleting it again, or a message that never existed, is a 404.
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Staff().Delete(third.MessageId));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Staff().Delete(Guid.NewGuid()));
    }

    [Fact]
    public async Task Delete_TheOnlyMessage_LeavesAnEmptyPreview()
    {
        NewRecruiter();
        var application = SeedApplication();
        var started = await StaffStarts(application, "Oops, wrong candidate");

        await Staff().Delete(started.Messages.Single().MessageId);

        var after = await Staff().GetConversation(started.ConversationId);
        Assert.Empty(after.Messages);
        Assert.Null(after.LastMessagePreview);
    }

    // ---------- authorization: participants only ----------

    [Fact]
    public async Task ANonParticipant_IsForbidden_OnEveryOperation()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application);
        var message = started.Messages.Single();

        // Another recruiter with every candidate permission, but not in the thread.
        NewRecruiter();
        await Assert.ThrowsAsync<ForbiddenException>(() => Staff().GetConversation(started.ConversationId));
        await Assert.ThrowsAsync<ForbiddenException>(() => Staff().PostMessage(started.ConversationId, new CreateMessageModel { Body = "hi" }));
        await Assert.ThrowsAsync<ForbiddenException>(() => Staff().MarkRead(started.ConversationId));
        await Assert.ThrowsAsync<ForbiddenException>(() => Staff().Archive(started.ConversationId, true));
        await Assert.ThrowsAsync<ForbiddenException>(() => Staff().Delete(message.MessageId));
        Assert.Empty((await Staff().GetConversations(null, true)).Items);
        Assert.Equal(0, (await Staff().GetUnreadCount()).Count);

        // Another candidate (who has their own party) is just as locked out.
        var johns = SeedApplication("john@example.com", jobRecruiter: recruiter, firstName: "John");
        SignInAsCandidate("john@example.com");
        await Candidate().CreateConversation(Start(johns.TicketId, "Mine"));
        await Assert.ThrowsAsync<ForbiddenException>(() => Candidate().GetConversation(started.ConversationId));
        await Assert.ThrowsAsync<ForbiddenException>(() => Candidate().PostMessage(started.ConversationId, new CreateMessageModel { Body = "hi" }));
        await Assert.ThrowsAsync<ForbiddenException>(() => Candidate().MarkRead(started.ConversationId));
        await Assert.ThrowsAsync<ForbiddenException>(() => Candidate().Archive(started.ConversationId, true));
        await Assert.ThrowsAsync<ForbiddenException>(() => Candidate().Delete(message.MessageId));
        Assert.DoesNotContain((await Candidate().GetConversations(null, true)).Items, x => x.ConversationId == started.ConversationId);
    }

    [Fact]
    public async Task AnAccountThatHasNeverMessaged_IsForbiddenNotNotFound_ForARealConversation()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application);

        SignInAsCandidate("stranger@example.com");

        await Assert.ThrowsAsync<ForbiddenException>(() => Candidate().GetConversation(started.ConversationId));
        Assert.Empty((await Candidate().GetConversations(null, false)).Items);
    }

    [Fact]
    public async Task AnUnknownConversation_IsNotFound_OnEveryOperation()
    {
        NewRecruiter();
        var unknown = Guid.NewGuid();
        var body = new CreateMessageModel { Body = "hi" };

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Staff().GetConversation(unknown));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Staff().PostMessage(unknown, body));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Staff().MarkRead(unknown));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Staff().Archive(unknown, true));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Candidate().GetConversation(unknown));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Candidate().PostMessage(unknown, body));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Candidate().MarkRead(unknown));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Candidate().Archive(unknown, true));
    }

    [Fact]
    public async Task ReadOperations_NeverCreateAParty()
    {
        NewRecruiter();

        Assert.Empty((await Staff().GetConversations(null, true)).Items);
        Assert.Equal(0, (await Staff().GetUnreadCount()).Count);
        Assert.Empty((await Candidate().GetConversations(null, true)).Items);
        Assert.Equal(0, (await Candidate().GetUnreadCount()).Count);

        Assert.Equal(0, PartyCount());
    }

    // ---------- the candidate identity fails closed ----------

    [Fact]
    public async Task Candidate_WithNoUsableIdentity_SeesNothingAndCannotWrite()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application);

        foreach (var context in new[]
        {
            new CandidateContextService(),
            new CandidateContextService { Email = Jane, TenantId = Guid.NewGuid() }, // a session for another tenant
            new CandidateContextService { Email = Jane },
            new CandidateContextService { Email = "  ", TenantId = TenantId },
        })
        {
            _candidate = context;

            Assert.Empty((await Candidate().GetConversations(null, true)).Items);
            Assert.Equal(0, (await Candidate().GetUnreadCount()).Count);
            await Assert.ThrowsAsync<ForbiddenException>(() => Candidate().GetConversation(started.ConversationId));
            await Assert.ThrowsAsync<ForbiddenException>(() => Candidate().CreateConversation(Start(application.TicketId)));
            await Assert.ThrowsAsync<ForbiddenException>(() => Candidate().PostMessage(started.ConversationId, new CreateMessageModel { Body = "hi" }));
        }

        Assert.Single((await Staff().GetConversation(started.ConversationId)).Messages); // nothing leaked in
    }

    // ---------- confidential jobs ----------

    [Fact]
    public async Task ARecruiterWhoCannotViewAConfidentialJob_CannotStartOrSeeItsConversations()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter, confidential: true);

        // No ViewConfidentialJobs and no grant on the job: indistinguishable from an unknown ticket.
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Staff().CreateConversation(Start(application.TicketId)));
        Assert.Equal(0, PartyCount());
    }

    [Fact]
    public async Task AConversationOnAJobThatBecameConfidential_IsHiddenFromARecruiterWithoutAccess_ButNotFromTheCandidateOrAnAdmin()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application);
        await Candidate().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Reply" });
        Assert.Equal(1, (await Staff().GetUnreadCount()).Count);

        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == application.JobId).IsConfidential = true;
            context.SaveChanges();
        }

        Assert.Empty((await Staff().GetConversations(null, true)).Items);
        Assert.Equal(0, (await Staff().GetUnreadCount()).Count);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Staff().GetConversation(started.ConversationId));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Staff().PostMessage(started.ConversationId, new CreateMessageModel { Body = "hi" }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Staff().MarkRead(started.ConversationId));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Staff().Delete(started.Messages.Single().MessageId));

        // The candidate is unaffected, and so is a caller who does hold ViewConfidentialJobs (the
        // admin is not a participant, so they are refused for that reason instead).
        Assert.Equal(2, (await Candidate().GetConversation(started.ConversationId)).Messages.Count);
        SignInAsAdmin();
        await Assert.ThrowsAsync<ForbiddenException>(() => Staff().GetConversation(started.ConversationId));
    }

    [Fact]
    public async Task AConversationOnADeletedTicket_IsHiddenFromTheRecruiter()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application);

        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == application.TicketId).IsDeleted = true;
            context.SaveChanges();
        }

        Assert.Empty((await Staff().GetConversations(null, true)).Items);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Staff().GetConversation(started.ConversationId));
    }

    // ---------- lists ----------

    [Fact]
    public async Task GetConversations_IsMostRecentlyActiveFirst_AndOnlyTheCallersOwn()
    {
        var recruiter = NewRecruiter();
        var one = SeedApplication("one@example.com", jobRecruiter: recruiter, jobTitle: "Job One", firstName: "One");
        var two = SeedApplication("two@example.com", jobRecruiter: recruiter, jobTitle: "Job Two", firstName: "Two");
        var other = NewRecruiter();
        var othersApplication = SeedApplication("three@example.com", jobRecruiter: other, jobTitle: "Job Three", firstName: "Three");
        SignInAs(other);
        await StaffStarts(othersApplication);

        SignInAs(recruiter);
        var first = await StaffStarts(one, "to one");
        var second = await StaffStarts(two, "to two");
        await Staff().PostMessage(first.ConversationId, new CreateMessageModel { Body = "to one again" });

        var items = (await Staff().GetConversations(null, false)).Items;

        Assert.Equal([first.ConversationId, second.ConversationId], items.Select(x => x.ConversationId).ToArray());
        Assert.Equal("to one again", items[0].LastMessagePreview);
        Assert.Equal("Job One", items[0].JobTitle);
        Assert.Equal("One Test", items[0].Participants.Single(x => !x.IsSelf).DisplayName);
    }

    [Fact]
    public async Task ADeletedRecruiterAccount_ShowsAsDeletedAccount_ToTheCandidate()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application);
        using (var context = OpenTenantContext())
        {
            context.UserAccount.Remove(context.UserAccount.Single(x => x.UserId == recruiter));
            context.SaveChanges();
        }

        var view = await Candidate().GetConversation(started.ConversationId);

        var peer = view.Participants.Single(x => !x.IsSelf);
        Assert.Equal(MessagePartyTypeConstants.Staff, peer.PartyType);
        Assert.Equal("Deleted account", peer.DisplayName);
        Assert.Equal("Deleted account", view.Messages.Single().SenderDisplayName);
    }

    // ---------- notifications ----------

    [Fact]
    public async Task WhenARecruiterWrites_TheCandidateIsEmailedALinkToTheThread_ButNotWhenTheCandidateWrites()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);

        var started = await StaffStarts(application, "Hello Jane, can we talk?");

        var (to, subject, body) = Assert.Single(_emailSender.Sent);
        Assert.Equal(Jane, to);
        Assert.Contains("Acme Test Co", subject);
        Assert.Contains("Staff Engineer", subject);
        Assert.Contains($"{BaseUrl}/careers/{Slug}/my/messages/{started.ConversationId}", body);
        Assert.Contains("Hello Jane, can we talk?", body);

        await Candidate().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Sure" });
        Assert.Single(_emailSender.Sent); // the recruiter's sidebar badge covers this direction
    }

    [Fact]
    public async Task TheCandidateIsEmailedAtMostOncePerConversationPerWindow()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application, "One");

        await Staff().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Two" });
        await Staff().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Three" });
        Assert.Single(_emailSender.Sent);

        // Another conversation is throttled separately.
        var otherApplication = SeedApplication(jobRecruiter: recruiter, jobTitle: "Other Job");
        await StaffStarts(otherApplication, "Different thread");
        Assert.Equal(2, _emailSender.Sent.Count);

        // Once the window has passed, the next message emails again.
        var context = serviceConfiguration.TenantContext;
        var participant = context.ConversationParticipant.Single(x => x.ConversationId == started.ConversationId && x.Party!.CandidateEmail != null);
        participant.LastNotifiedTimestamp = DateTime.UtcNow - MessageService.NotificationWindow - TimeSpan.FromMinutes(1);
        context.SaveChanges();

        await Staff().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Four" });
        Assert.Equal(3, _emailSender.Sent.Count);
    }

    [Fact]
    public async Task AnArchivedConversationIsNotEmailedAbout()
    {
        var recruiter = NewRecruiter();
        var application = SeedApplication(jobRecruiter: recruiter);
        var started = await StaffStarts(application, "One");
        _emailSender.Sent.Clear();
        await Candidate().Archive(started.ConversationId, true);
        var context = serviceConfiguration.TenantContext;
        context.ConversationParticipant.Single(x => x.ConversationId == started.ConversationId && x.Party!.CandidateEmail != null).LastNotifiedTimestamp = null;
        context.SaveChanges();

        await Staff().PostMessage(started.ConversationId, new CreateMessageModel { Body = "Two" });

        Assert.Empty(_emailSender.Sent);
    }

    [Fact]
    public async Task WithoutAConfiguredSiteUrl_NoEmailIsSent_AndTheMessageStillSucceeds()
    {
        NewRecruiter();
        var application = SeedApplication();

        var started = await Staff(baseUrl: null).CreateConversation(Start(application.TicketId, "Hello"));

        Assert.Empty(_emailSender.Sent);
        Assert.Single(started.Messages);
    }

    [Fact]
    public async Task AFailingEmailSender_NeverFailsTheRequest()
    {
        NewRecruiter();
        var application = SeedApplication();
        var staff = Staff(new ThrowingEmailSender());

        var started = await staff.CreateConversation(Start(application.TicketId, "Hello"));
        var posted = await staff.PostMessage(started.ConversationId, new CreateMessageModel { Body = "Still here" });

        Assert.Equal("Still here", posted.Body);
        Assert.Equal(2, (await staff.GetConversation(started.ConversationId)).Messages.Count);
    }

    private sealed class ThrowingEmailSender : IEmailSender
    {
        public Task Send(string toEmail, string subject, string body) => throw new InvalidOperationException("smtp is down");
    }
}
