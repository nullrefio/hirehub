using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Job.Services;
using Nullref.HireHub.Services.Core.Features.JobKickoff.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Services;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;
using Nullref.HireHub.Services.Core.Features.Scorecard.Services;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

/// <summary>Builders and seeding for the recruiter-mobile slice tests. It sits on the board-signals base so the pipeline world, the clock (<see cref="BoardSignalsTestBase.Now"/>)
/// and the ticket, panel and scorecard seeding are shared. Callers sign in with <c>SignInAsUserWithPermissions</c> (or <c>SignInAsAdmin</c>).</summary>
public abstract class RecruiterMobileTestBase : BoardSignalsTestBase
{
    protected readonly FakeResumeStorageService ResumeStorage = new();

    protected UserAccountService BuildUserAccounts() => GetService<UserAccountService>(OpenAdminContext());

    protected OfferService BuildOfferService() => GetService<OfferService>(GetJobAuthorizationService(), GetService<AuditService>(), new OfferLetterRenderingService());

    protected RecruiterTodayService BuildToday() => GetService<RecruiterTodayService>(GetJobAuthorizationService(), BuildUserAccounts(), BuildOfferService());

    protected RecruiterJobService BuildJobs() => GetService<RecruiterJobService>(GetJobAuthorizationService(), BuildUserAccounts());

    protected RecruiterTicketService BuildTickets() => GetService<RecruiterTicketService>(GetJobAuthorizationService(), GetTicketService());

    protected RecruiterTicketService BuildEnforcingTickets() => GetService<RecruiterTicketService>(GetJobAuthorizationService(), GetEnforcingTicketService());

    protected RecruiterCandidateService BuildCandidates()
        => GetService<RecruiterCandidateService>(GetJobAuthorizationService(), BuildUserAccounts(), GetService<AuditService>(), ResumeStorage);

    /// <summary>Gives the user a role on a job (<see cref="TenantEntity.JobRoleActor"/>).</summary>
    protected void Grant(Guid userId, Guid jobId, JobRoleConstants role)
    {
        using var context = OpenTenantContext();
        context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, UserId = userId, JobRole = role });
        context.SaveChanges();
    }

    protected void SetRecruiter(Guid jobId, Guid? userId)
    {
        using var context = OpenTenantContext();
        context.Job.Single(x => x.Id == jobId).RecruiterUserId = userId;
        context.SaveChanges();
    }

    protected void SetMilestone(Guid stageId, StageMilestoneConstants milestone)
    {
        using var context = OpenTenantContext();
        context.PipelineStage.Single(x => x.Id == stageId).Milestone = milestone;
        context.SaveChanges();
    }

    protected void SetJobOpen(Guid jobId, bool open)
    {
        using var context = OpenTenantContext();
        context.Job.Single(x => x.Id == jobId).IsOpen = open;
        context.SaveChanges();
    }

    /// <summary>A ticket created at <paramref name="createdAt"/> (CreatedTimestamp is stamped at insert time, so it is forced), entered into
    /// <paramref name="stageId"/> at <paramref name="enteredAt"/> (default: the same moment).</summary>
    protected Guid SeedTicketAt(World world, DateTime createdAt, Guid? stageId = null, DateTime? enteredAt = null, Guid? jobId = null, Guid? candidateId = null,
        Guid? assignedTo = null, string? blockedReason = null)
    {
        using var context = OpenTenantContext();
        var ticket = new TenantEntity.Ticket
        {
            PortalToken = Guid.NewGuid().ToString("N"),
            Title = "card",
            CandidateId = candidateId ?? world.CandidateId,
            JobId = jobId ?? world.JobId,
            CurrentStageId = stageId ?? world.ActiveStageId,
            CurrentStageEnteredAt = enteredAt ?? createdAt,
            AssignedToUserId = assignedTo,
            BlockedReason = blockedReason,
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();
        ticket.GetType().GetProperty("CreatedTimestamp")!.SetValue(ticket, createdAt);
        context.SaveChanges();
        return ticket.Id;
    }

    protected Guid SeedOutcomeReason(StageKindConstants kind, string name)
    {
        using var context = OpenTenantContext();
        var reason = new TenantEntity.OutcomeReason { Name = name, StageKind = kind };
        context.OutcomeReason.Add(reason);
        context.SaveChanges();
        return reason.Id;
    }

    protected Guid SeedCandidateWith(string first, string last, string? email = null, string? phone = null, params string[] tags)
    {
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate { FirstName = first, LastName = last, Email = email, Phone = phone, Tags = tags.ToList() };
        context.Candidate.Add(candidate);
        context.SaveChanges();
        return candidate.Id;
    }

    protected void SeedNote(Guid candidateId, Guid authorId, string body, DateTime at, CandidateNoteKindConstants kind = CandidateNoteKindConstants.Note,
        CandidateContactOutcomeConstants? outcome = null)
    {
        using var context = OpenTenantContext();
        var note = new TenantEntity.CandidateNote { CandidateId = candidateId, AuthorUserId = authorId, Body = body, Kind = kind, Outcome = outcome };
        context.CandidateNote.Add(note);
        context.SaveChanges();
        note.GetType().GetProperty("CreatedTimestamp")!.SetValue(note, at);
        context.SaveChanges();
    }

    protected void SeedTransition(Guid ticketId, Guid? from, Guid to, DateTime at, Guid? actor = null, string? note = null, bool automated = false)
    {
        using var context = OpenTenantContext();
        context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
        {
            TicketId = ticketId, FromStageId = from, ToStageId = to, OccurredAt = at, ActorUserId = actor, Note = note, IsAutomated = automated,
        });
        context.SaveChanges();
    }

    /// <summary>A conversation about a ticket between a candidate party and the given staff users; returns its id.</summary>
    protected Guid SeedConversation(Guid ticketId, string candidateEmail, params Guid[] staffUserIds)
    {
        using var context = OpenTenantContext();
        var candidateParty = context.Party.FirstOrDefault(x => x.CandidateEmail == candidateEmail) ?? new TenantEntity.Party { CandidateEmail = candidateEmail };
        if (context.Entry(candidateParty).State == EntityState.Detached)
            context.Party.Add(candidateParty);
        var conversation = new TenantEntity.Conversation { TicketId = ticketId, Subject = "Hello", LastMessageTimestamp = Now };
        context.Conversation.Add(conversation);
        context.ConversationParticipant.Add(new TenantEntity.ConversationParticipant { ConversationId = conversation.Id, PartyId = candidateParty.Id });
        foreach (var staffId in staffUserIds)
        {
            var party = context.Party.FirstOrDefault(x => x.StaffUserId == staffId) ?? new TenantEntity.Party { StaffUserId = staffId };
            if (context.Entry(party).State == EntityState.Detached)
                context.Party.Add(party);
            context.ConversationParticipant.Add(new TenantEntity.ConversationParticipant { ConversationId = conversation.Id, PartyId = party.Id });
        }

        context.SaveChanges();
        return conversation.Id;
    }

    protected void SeedMessage(Guid conversationId, string? candidateEmail, Guid? staffUserId, string body, DateTime at)
    {
        using var context = OpenTenantContext();
        var senderId = candidateEmail != null
            ? context.Party.Single(x => x.CandidateEmail == candidateEmail).Id
            : context.Party.Single(x => x.StaffUserId == staffUserId).Id;
        var message = new TenantEntity.Message { ConversationId = conversationId, SenderPartyId = senderId, Body = body, SentTimestamp = at };
        context.Message.Add(message);
        var conversation = context.Conversation.Single(x => x.Id == conversationId);
        if (at > conversation.LastMessageTimestamp)
        {
            conversation.LastMessageTimestamp = at;
            conversation.LastMessagePreview = body;
        }

        context.SaveChanges();
    }

    protected void MarkRead(Guid conversationId, Guid staffUserId, DateTime at)
    {
        using var context = OpenTenantContext();
        var partyId = context.Party.Single(x => x.StaffUserId == staffUserId).Id;
        context.ConversationParticipant.Single(x => x.ConversationId == conversationId && x.PartyId == partyId).LastReadTimestamp = at;
        context.SaveChanges();
    }

    protected Guid SeedPendingOffer(Guid ticketId, DateTime submittedAt, decimal amount = 100000m)
    {
        using var context = OpenTenantContext();
        var offer = new TenantEntity.Offer
        {
            TicketId = ticketId, Status = OfferStatusConstants.PendingApproval, CompensationAmount = amount, CompensationCurrency = "USD",
            StartDate = submittedAt.AddDays(30), SubmittedForApprovalAt = submittedAt,
        };
        context.Offer.Add(offer);
        context.SaveChanges();
        return offer.Id;
    }

    protected JobService BuildJobService() => GetService<JobService>(GetJobAuthorizationService());

    protected RecruiterApprovalService BuildApprovals()
        => GetService<RecruiterApprovalService>(GetJobAuthorizationService(), BuildUserAccounts(), BuildOfferService(), BuildJobService(), GetService<JobKickoffService>());

    protected RecruiterInterviewService BuildInterviews() => GetService<RecruiterInterviewService>();

    protected RecruiterScorecardService BuildScorecards()
        => GetService<RecruiterScorecardService>(GetService<ScorecardSubmissionService>(GetJobAuthorizationService()));

    protected RecruiterReviewService BuildReview() => GetService<RecruiterReviewService>(BuildCandidates());

    protected Guid SeedOpening(Guid jobId, OpeningApprovalStatusConstants status = OpeningApprovalStatusConstants.Pending, string code = "OPN-1")
    {
        using var context = OpenTenantContext();
        var opening = new TenantEntity.Opening { JobId = jobId, OpeningCode = code, ApprovalStatus = status };
        context.Opening.Add(opening);
        context.SaveChanges();
        return opening.Id;
    }

    protected void SeedKickoff(Guid jobId, DateTime? hiringManagerSigned = null, DateTime? recruiterSigned = null, DateTime? coordinatorSigned = null)
    {
        using var context = OpenTenantContext();
        context.JobKickoff.Add(new TenantEntity.JobKickoff
        {
            JobId = jobId, Objectives = "Fill the ICU", Qualifications = "RN, BLS",
            HiringManagerApprovedAt = hiringManagerSigned, RecruiterApprovedAt = recruiterSigned, CoordinatorApprovedAt = coordinatorSigned,
        });
        context.SaveChanges();
    }

    /// <summary>A scorecard for the job with two categories (two attributes in the first, one in the second); returns the attribute ids in display order.</summary>
    protected List<Guid> SeedJobScorecard(Guid jobId)
    {
        using var context = OpenTenantContext();
        var scorecard = new TenantEntity.Scorecard { JobId = jobId, Name = "Nurse scorecard" };
        context.Scorecard.Add(scorecard);
        var skills = new TenantEntity.ScorecardCategory { ScorecardId = scorecard.Id, Name = "Skills", DisplayOrder = 0 };
        var culture = new TenantEntity.ScorecardCategory { ScorecardId = scorecard.Id, Name = "Culture", DisplayOrder = 1 };
        context.ScorecardCategory.AddRange(skills, culture);
        var attributes = new[]
        {
            new TenantEntity.ScorecardAttribute { ScorecardCategoryId = skills.Id, Name = "Triage", DisplayOrder = 0 },
            new TenantEntity.ScorecardAttribute { ScorecardCategoryId = skills.Id, Name = "Charting", DisplayOrder = 1 },
            new TenantEntity.ScorecardAttribute { ScorecardCategoryId = culture.Id, Name = "Teamwork", DisplayOrder = 0 },
        };
        context.ScorecardAttribute.AddRange(attributes);
        context.SaveChanges();
        return attributes.Select(a => a.Id).ToList();
    }

    /// <summary>Makes the attribute a focus attribute of the kit and adds one question; returns the question id.</summary>
    protected Guid SeedKitFocusAndQuestion(Guid kitId, Guid focusAttributeId, string question = "Describe a code blue.")
    {
        using var context = OpenTenantContext();
        context.InterviewKitFocusAttribute.Add(new TenantEntity.InterviewKitFocusAttribute { InterviewKitId = kitId, ScorecardAttributeId = focusAttributeId });
        var q = new TenantEntity.CustomQuestion { InterviewKitId = kitId, Text = question };
        context.CustomQuestion.Add(q);
        context.SaveChanges();
        return q.Id;
    }

    protected void SetPanelLocation(Guid panelId, string? location)
    {
        using var context = OpenTenantContext();
        context.InterviewPanel.Single(x => x.Id == panelId).Location = location;
        context.SaveChanges();
    }
}
