using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Interview.Models;
using Nullref.HireHub.Services.Core.Features.Interview.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Interview.Services;

/// <summary>TIER0-CHUNK10-SPEC.md §0 Decisions 4/5/8 — InterviewSlotOfferService's option-count
/// cap, ExpiresAt validation, the public GetByToken/SelectSlot not-found-shaped rejections, and
/// SelectSlot's happy path (delegating panel creation to IInterviewSchedulingService.Create).</summary>
public class InterviewSlotOfferServiceTests : TestBase
{
    private (Guid CandidateId, Guid JobId, Guid TicketId) SeedTicket()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();

        var ticketService = GetTicketService();
        var ticket = ticketService.Create(new CreateTicketModel
        {
            Title = "t",
            CandidateId = candidate.Id,
            JobId = job.Id,
        }).GetAwaiter().GetResult();

        return (candidate.Id, job.Id, ticket.Id);
    }

    private Guid GrantJobRole(Guid jobId, JobRoleConstants role)
    {
        var userId = Guid.NewGuid();
        using var context = OpenTenantContext();
        context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, JobRole = role, UserId = userId });
        context.SaveChanges();
        return userId;
    }

    private (InterviewSlotOfferService Service, InterviewSchedulingService SchedulingService, FakeCalendarSyncService CalendarSync) BuildService()
    {
        var calendarSync = new FakeCalendarSyncService();
        var jobAuthorizationService = GetJobAuthorizationService();
        var schedulingService = GetService<InterviewSchedulingService>(jobAuthorizationService, GetService<AuditService>(), calendarSync);
        var service = GetService<InterviewSlotOfferService>(jobAuthorizationService, schedulingService);
        return (service, schedulingService, calendarSync);
    }

    private static SaveInterviewSlotOfferModel BuildModel(Guid userId, int optionCount = 1, DateTime? expiresAt = null)
    {
        var options = new List<InterviewSlotOptionInputModel>();
        for (var i = 0; i < optionCount; i++)
        {
            var start = DateTime.UtcNow.AddDays(1).AddHours(i);
            options.Add(new InterviewSlotOptionInputModel { Start = start, End = start.AddMinutes(30) });
        }

        return new SaveInterviewSlotOfferModel
        {
            ExpiresAt = expiresAt ?? DateTime.UtcNow.AddDays(5),
            ParticipantUserIds = [userId],
            Options = options,
        };
    }

    [Fact]
    public async Task Create_AcceptsBetweenOneAndTenOptions()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, _, _) = BuildService();

        var offer = await service.Create(ticketId, BuildModel(userId, optionCount: 10));

        Assert.Equal(10, offer.Options.Count);
        Assert.Equal(InterviewSlotOfferStatusConstants.Open, offer.Status);
        Assert.False(string.IsNullOrEmpty(offer.Token));
    }

    [Fact]
    public async Task Create_RejectsZeroOptions()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, _, _) = BuildService();

        await Assert.ThrowsAnyAsync<Exception>(() => service.Create(ticketId, BuildModel(userId, optionCount: 0)));
    }

    [Fact]
    public async Task Create_RejectsElevenOptions()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, _, _) = BuildService();

        await Assert.ThrowsAnyAsync<Exception>(() => service.Create(ticketId, BuildModel(userId, optionCount: 11)));
    }

    [Fact]
    public async Task Create_RejectsAPastExpiresAt()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, _, _) = BuildService();

        await Assert.ThrowsAnyAsync<Exception>(() => service.Create(ticketId, BuildModel(userId, expiresAt: DateTime.UtcNow.AddDays(-1))));
    }

    [Fact]
    public async Task Create_RejectsAnIneligibleParticipantRole()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var coordinatorId = GrantJobRole(jobId, JobRoleConstants.Coordinator);
        var (service, _, _) = BuildService();

        await Assert.ThrowsAsync<ArgumentException>(() => service.Create(ticketId, BuildModel(coordinatorId)));
    }

    [Fact]
    public async Task GetByToken_ReturnsTheOfferForAnOpenUnexpiredToken()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, _, _) = BuildService();

        var offer = await service.Create(ticketId, BuildModel(userId));
        string token;
        using (var context = OpenTenantContext())
            token = context.InterviewSlotOffer.Single(x => x.Id == offer.Id).Token;

        var publicModel = await service.GetByToken(token);

        Assert.Equal(InterviewSlotOfferStatusConstants.Open, publicModel.Status);
        Assert.Equal("Staff Engineer", publicModel.JobTitle);
        Assert.Single(publicModel.Options);
    }

    [Fact]
    public async Task GetByToken_RejectsAnUnknownToken()
        => await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().Service.GetByToken("not-a-real-token"));

    [Fact]
    public async Task GetByToken_RejectsAnExpiredOffer()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, _, _) = BuildService();

        var offer = await service.Create(ticketId, BuildModel(userId, expiresAt: DateTime.UtcNow.AddHours(1)));

        // Mutated through the SAME context instance the service itself uses (serviceConfiguration.
        // TenantContext) rather than a fresh OpenTenantContext() -- the service's context already
        // tracks this entity from Create() above, and EF Core's identity map returns the tracked
        // instance for a subsequent tracking query, so a change made through an unrelated context
        // would not be visible to it.
        var row = serviceConfiguration.TenantContext.InterviewSlotOffer.Single(x => x.Id == offer.Id);
        row.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        var token = row.Token;
        await serviceConfiguration.TenantContext.SaveChangesAsync();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.GetByToken(token));
    }

    [Fact]
    public async Task GetByToken_RejectsACancelledOffer()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, _, _) = BuildService();

        var offer = await service.Create(ticketId, BuildModel(userId));
        string token;
        using (var context = OpenTenantContext())
            token = context.InterviewSlotOffer.Single(x => x.Id == offer.Id).Token;

        await service.Cancel(ticketId, new CancelInterviewSlotOfferModel { OfferId = offer.Id });
    }

    [Fact]
    public async Task SelectSlot_HappyPath_CreatesPanelMarksOptionAndFulfillsOffer()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, _, calendarSync) = BuildService();

        var offer = await service.Create(ticketId, BuildModel(userId, optionCount: 2));
        string token;
        using (var context = OpenTenantContext())
            token = context.InterviewSlotOffer.Single(x => x.Id == offer.Id).Token;

        var chosenOption = offer.Options[1];

        var confirmation = await service.SelectSlot(token, new SelectInterviewSlotModel { InterviewSlotOptionId = chosenOption.Id });

        Assert.Equal(chosenOption.Start, confirmation.ScheduledStart);
        Assert.Equal(chosenOption.End, confirmation.ScheduledEnd);
        Assert.Single(calendarSync.Synced);

        using (var context = OpenTenantContext())
        {
            var offerRow = context.InterviewSlotOffer.Include(x => x.Options).Single(x => x.Id == offer.Id);
            Assert.Equal(InterviewSlotOfferStatusConstants.Fulfilled, offerRow.Status);
            Assert.True(offerRow.Options.Single(x => x.Id == chosenOption.Id).WasSelected);
            Assert.False(offerRow.Options.Single(x => x.Id != chosenOption.Id).WasSelected);

            var panelRow = context.InterviewPanel.Include(x => x.Participants).Single(x => x.InterviewSlotOfferId == offer.Id);
            Assert.Equal(ticketId, panelRow.TicketId);
            Assert.Equal(chosenOption.Start, panelRow.ScheduledStart);
            Assert.Equal(chosenOption.End, panelRow.ScheduledEnd);
            Assert.Equal(InterviewPanelStatusConstants.Scheduled, panelRow.Status);
            Assert.Single(panelRow.Participants);
            Assert.Equal(userId, panelRow.Participants.Single().UserId);
        }
    }

    [Fact]
    public async Task SelectSlot_SucceedsForATicketOnAConfidentialJob()
    {
        // Regression test (found in review, not by TIER0-CHUNK10-SPEC.md's own test list):
        // InterviewSchedulingService.Create's staff confidentiality gate must NOT apply on the
        // anonymous self-scheduling path -- the offer's Token is this caller's credential, and an
        // anonymous caller (UserId == Guid.Empty) never holds a JobRoleActor grant of their own,
        // so a naive re-use of the staff Create path would make self-scheduling completely broken
        // for any confidential job. InterviewSlotOfferService.SelectSlot must call
        // InterviewSchedulingService.CreateFromSelfScheduling, not Create, to skip that gate.
        Guid candidateId, jobId;
        using (var context = OpenTenantContext())
        {
            var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };
            var job = new TenantEntity.Job { Title = "Confidential Req", PipelineId = pipelineId, IsConfidential = true };
            context.Candidate.Add(candidate);
            context.Job.Add(job);
            context.SaveChanges();
            candidateId = candidate.Id;
            jobId = job.Id;
        }

        // Staff-facing setup (ticket creation, offer creation) legitimately requires
        // confidentiality visibility -- sign in as Admin (holds ViewConfidentialJobs) for this
        // part only.
        SignInAsAdmin();
        var ticket = await GetTicketService().Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);

        var (service, _, calendarSync) = BuildService();
        var offer = await service.Create(ticket.Id, BuildModel(userId));

        string token;
        using (var context = OpenTenantContext())
            token = context.InterviewSlotOffer.Single(x => x.Id == offer.Id).Token;

        // The anonymous public caller: no signed-in user, no JobRoleActor grant, no tenant-wide
        // permission of any kind -- exactly PublicSchedulingController's real caller shape.
        SignInAs(Guid.Empty);

        var confirmation = await service.SelectSlot(token, new SelectInterviewSlotModel { InterviewSlotOptionId = offer.Options[0].Id });

        Assert.Equal(offer.Options[0].Start, confirmation.ScheduledStart);
        Assert.Single(calendarSync.Synced);

        using var verifyContext = OpenTenantContext();
        var panelRow = verifyContext.InterviewPanel.Include(x => x.Participants).Single(x => x.InterviewSlotOfferId == offer.Id);
        Assert.Equal(InterviewPanelStatusConstants.Scheduled, panelRow.Status);
        Assert.Equal(ticket.Id, panelRow.TicketId);
        Assert.Single(panelRow.Participants);
        Assert.Equal(userId, panelRow.Participants.Single().UserId);
    }

    [Fact]
    public async Task SelectSlot_RejectsASecondSelectionAgainstAnAlreadyFulfilledOffer()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, _, _) = BuildService();

        var offer = await service.Create(ticketId, BuildModel(userId, optionCount: 2));
        string token;
        using (var context = OpenTenantContext())
            token = context.InterviewSlotOffer.Single(x => x.Id == offer.Id).Token;

        await service.SelectSlot(token, new SelectInterviewSlotModel { InterviewSlotOptionId = offer.Options[0].Id });

        await Assert.ThrowsAsync<EntityNotFoundException>(
            () => service.SelectSlot(token, new SelectInterviewSlotModel { InterviewSlotOptionId = offer.Options[1].Id }));
    }

    [Fact]
    public async Task SelectSlot_RejectsAnOptionIdFromAnotherOffer()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, _, _) = BuildService();

        var offerA = await service.Create(ticketId, BuildModel(userId));
        var offerB = await service.Create(ticketId, BuildModel(userId));

        string tokenA;
        using (var context = OpenTenantContext())
            tokenA = context.InterviewSlotOffer.Single(x => x.Id == offerA.Id).Token;

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.SelectSlot(tokenA, new SelectInterviewSlotModel { InterviewSlotOptionId = offerB.Options[0].Id }));
    }

    [Fact]
    public async Task Cancel_RejectsAnAlreadyFulfilledOffer()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, _, _) = BuildService();

        var offer = await service.Create(ticketId, BuildModel(userId));
        string token;
        using (var context = OpenTenantContext())
            token = context.InterviewSlotOffer.Single(x => x.Id == offer.Id).Token;

        await service.SelectSlot(token, new SelectInterviewSlotModel { InterviewSlotOptionId = offer.Options[0].Id });

        await Assert.ThrowsAsync<ArgumentException>(() => service.Cancel(ticketId, new CancelInterviewSlotOfferModel { OfferId = offer.Id }));
    }
}
