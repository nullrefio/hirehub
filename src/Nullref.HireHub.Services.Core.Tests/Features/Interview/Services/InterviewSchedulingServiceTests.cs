using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Interview.Models;
using Nullref.HireHub.Services.Core.Features.Interview.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Interview.Services;

/// <summary>A capturing fake ICalendarSyncService — these tests only need to know Sync/Unsync
/// were called, not any real calendar behaviour (NoopCalendarSyncServiceTests covers the
/// placeholder's own logging behaviour directly).</summary>
public class FakeCalendarSyncService : ICalendarSyncService
{
    public List<InterviewPanelModel> Synced { get; } = [];
    public List<Guid> Unsynced { get; } = [];

    public Task Sync(InterviewPanelModel panel)
    {
        Synced.Add(panel);
        return Task.CompletedTask;
    }

    public Task Unsync(Guid interviewPanelId)
    {
        Unsynced.Add(interviewPanelId);
        return Task.CompletedTask;
    }
}

/// <summary>TIER0-CHUNK10-SPEC.md §0 Decisions 1-3/11 — InterviewSchedulingService's
/// participant-role validation and the create-vs-update/cancel audit-logging asymmetry.</summary>
public class InterviewSchedulingServiceTests : TestBase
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

    private (InterviewSchedulingService Service, FakeCalendarSyncService CalendarSync) BuildService()
    {
        var calendarSync = new FakeCalendarSyncService();
        var service = GetService<InterviewSchedulingService>(GetJobAuthorizationService(), GetService<AuditService>(), calendarSync);
        return (service, calendarSync);
    }

    [Theory]
    [InlineData(JobRoleConstants.Interviewer)]
    [InlineData(JobRoleConstants.HiringManager)]
    public async Task Create_AcceptsAValidParticipantRole(JobRoleConstants role)
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, role);
        var (service, calendarSync) = BuildService();

        var panel = await service.Create(ticketId, new SaveInterviewPanelModel
        {
            ScheduledStart = DateTime.UtcNow.AddDays(1),
            ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1),
            ParticipantUserIds = [userId],
        });

        Assert.Equal(InterviewPanelStatusConstants.Scheduled, panel.Status);
        Assert.Contains(userId, panel.ParticipantUserIds);
        Assert.Single(calendarSync.Synced);
    }

    [Theory]
    [InlineData(JobRoleConstants.Coordinator)]
    [InlineData(JobRoleConstants.Approver)]
    [InlineData(JobRoleConstants.Observer)]
    public async Task Create_RejectsAnIneligibleParticipantRole_NamingTheOffendingUser(JobRoleConstants role)
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, role);
        var (service, _) = BuildService();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => service.Create(ticketId, new SaveInterviewPanelModel
        {
            ScheduledStart = DateTime.UtcNow.AddDays(1),
            ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1),
            ParticipantUserIds = [userId],
        }));

        Assert.Contains(userId.ToString(), ex.Message);
    }

    [Fact]
    public async Task Create_RejectsAParticipantWithNoJobRoleActorRowAtAll()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var strangerId = Guid.NewGuid();
        var (service, _) = BuildService();

        await Assert.ThrowsAsync<ArgumentException>(() => service.Create(ticketId, new SaveInterviewPanelModel
        {
            ScheduledStart = DateTime.UtcNow.AddDays(1),
            ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1),
            ParticipantUserIds = [strangerId],
        }));
    }

    [Fact]
    public async Task Create_DoesNotWriteAnAuditEntry()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, _) = BuildService();

        await service.Create(ticketId, new SaveInterviewPanelModel
        {
            ScheduledStart = DateTime.UtcNow.AddDays(1),
            ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1),
            ParticipantUserIds = [userId],
        });

        using var context = OpenTenantContext();
        Assert.Empty(context.AuditEntry);
    }

    [Fact]
    public async Task Create_RejectsWhenScheduledEndIsNotAfterScheduledStart()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, _) = BuildService();

        var start = DateTime.UtcNow.AddDays(1);

        await Assert.ThrowsAnyAsync<Exception>(() => service.Create(ticketId, new SaveInterviewPanelModel
        {
            ScheduledStart = start,
            ScheduledEnd = start,
            ParticipantUserIds = [userId],
        }));
    }

    [Fact]
    public async Task Update_ReplacesTimeAndParticipants_SyncsAndAudits()
    {
        var (candidateId, jobId, ticketId) = SeedTicket();
        var firstUser = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var secondUser = GrantJobRole(jobId, JobRoleConstants.HiringManager);
        var (service, calendarSync) = BuildService();

        var panel = await service.Create(ticketId, new SaveInterviewPanelModel
        {
            ScheduledStart = DateTime.UtcNow.AddDays(1),
            ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1),
            ParticipantUserIds = [firstUser],
        });

        var newStart = DateTime.UtcNow.AddDays(2);
        var updated = await service.Update(ticketId, new UpdateInterviewSchedulingModel
        {
            PanelId = panel.Id,
            Panel = new SaveInterviewPanelModel
            {
                ScheduledStart = newStart,
                ScheduledEnd = newStart.AddHours(1),
                Location = "Room 2",
                ParticipantUserIds = [secondUser],
            },
        });

        Assert.Equal(newStart, updated.ScheduledStart);
        Assert.Equal("Room 2", updated.Location);
        Assert.Equal([secondUser], updated.ParticipantUserIds);
        Assert.Equal(2, calendarSync.Synced.Count);

        using var context = OpenTenantContext();
        var row = Assert.Single(context.AuditEntry);
        Assert.Equal(AuditSubjectTypeConstants.Candidate, row.SubjectType);
        Assert.Equal(candidateId, row.SubjectId);
        Assert.Equal(AuditActionConstants.Update, row.Action);
    }

    [Fact]
    public async Task Cancel_SetsCancelled_UnsyncsAndAudits()
    {
        var (candidateId, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, calendarSync) = BuildService();

        var panel = await service.Create(ticketId, new SaveInterviewPanelModel
        {
            ScheduledStart = DateTime.UtcNow.AddDays(1),
            ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1),
            ParticipantUserIds = [userId],
        });

        var cancelled = await service.Cancel(ticketId, new CancelInterviewSchedulingModel { PanelId = panel.Id });

        Assert.Equal(InterviewPanelStatusConstants.Cancelled, cancelled.Status);
        Assert.Contains(panel.Id, calendarSync.Unsynced);

        using var context = OpenTenantContext();
        var row = Assert.Single(context.AuditEntry);
        Assert.Equal(candidateId, row.SubjectId);
    }

    [Fact]
    public async Task Cancel_RejectsCancellingAnAlreadyCancelledPanel()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, _) = BuildService();

        var panel = await service.Create(ticketId, new SaveInterviewPanelModel
        {
            ScheduledStart = DateTime.UtcNow.AddDays(1),
            ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1),
            ParticipantUserIds = [userId],
        });

        await service.Cancel(ticketId, new CancelInterviewSchedulingModel { PanelId = panel.Id });

        await Assert.ThrowsAsync<ArgumentException>(() => service.Cancel(ticketId, new CancelInterviewSchedulingModel { PanelId = panel.Id }));
    }

    [Fact]
    public async Task List_ReturnsPanelsOldestFirst()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var userId = GrantJobRole(jobId, JobRoleConstants.Interviewer);
        var (service, _) = BuildService();

        var laterStart = DateTime.UtcNow.AddDays(3);
        var earlierStart = DateTime.UtcNow.AddDays(1);

        await service.Create(ticketId, new SaveInterviewPanelModel { ScheduledStart = laterStart, ScheduledEnd = laterStart.AddHours(1), ParticipantUserIds = [userId] });
        await service.Create(ticketId, new SaveInterviewPanelModel { ScheduledStart = earlierStart, ScheduledEnd = earlierStart.AddHours(1), ParticipantUserIds = [userId] });

        var list = (await service.List(ticketId)).Items;

        Assert.Equal(2, list.Count);
        Assert.Equal(earlierStart, list[0].ScheduledStart);
        Assert.Equal(laterStart, list[1].ScheduledStart);
    }
}
