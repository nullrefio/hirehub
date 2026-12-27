using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Workflow.Models;
using Nullref.HireHub.Services.Core.Features.Workflow.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Email.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Workflow.Services;

/// <summary>TIER0-CHUNK16-SPEC.md §10 — the three in-scope effect kinds, run best-effort in
/// Ordinal order after the move has already committed (§0 Decision 10).</summary>
public class TransitionEffectExecutionServiceTests : TestBase
{
    private (Guid PipelineId, List<Guid> StageIds) SeededStages()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var stageIds = context.PipelineStage
            .Where(x => x.PipelineId == pipelineId)
            .OrderBy(x => x.Ordinal)
            .Select(x => x.Id)
            .ToList();
        return (pipelineId, stageIds);
    }

    private (Guid TicketId, Guid JobId, Guid CandidateId) SeedTicket(Guid pipelineId, Guid stageId, string? candidateEmail = "ada@example.com")
    {
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = candidateEmail };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();

        var ticket = new TenantEntity.Ticket
        {
            Title = "t",
            CandidateId = candidate.Id,
            JobId = job.Id,
            CurrentStageId = stageId,
            PortalToken = Guid.NewGuid().ToString("N"),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();

        return (ticket.Id, job.Id, candidate.Id);
    }

    private Guid AddTicketStageTransitionRow(Guid ticketId, Guid? fromStageId, Guid toStageId)
    {
        using var context = OpenTenantContext();
        var row = new TenantEntity.TicketStageTransition
        {
            TicketId = ticketId,
            FromStageId = fromStageId,
            ToStageId = toStageId,
            OccurredAt = DateTime.UtcNow,
            WasSkipped = false,
            IsAutomated = false,
        };
        context.TicketStageTransition.Add(row);
        context.SaveChanges();
        return row.Id;
    }

    private (TransitionEffectExecutionService Service, FakeEmailSender Sender) BuildService()
    {
        var sender = new FakeEmailSender();
        var ticketEmailService = GetService<TicketEmailService>(GetJobAuthorizationService(), GetService<AuditService>(), sender, new EmailRenderingService());
        var service = GetService<TransitionEffectExecutionService>(ticketEmailService, GetService<Nullref.HireHub.Services.Core.Features.Assignment.Services.AssignmentService>(GetJobAuthorizationService(), GetService<AuditService>()));
        return (service, sender);
    }

    [Fact]
    public async Task Execute_SendEmailEffect_CallsTicketEmailServiceSendWithTheConfiguredTemplate()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[1]);
        var (service, sender) = BuildService();

        var templateService = GetService<EmailTemplateService>();
        var template = await templateService.Create(new SaveEmailTemplateModel { Name = "t", Subject = "Hi {{candidate.first_name}}", Body = "Body" });

        var workflowService = GetWorkflowService();
        var transition = await workflowService.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[1], Name = "Advance" });
        await workflowService.AddEffect(transition.Id, new CreateTransitionEffectModel
        {
            EffectKind = EffectKindConstants.SendEmail,
            Ordinal = 0,
            Config = new TransitionEffectConfigModel { EmailTemplateId = template.Id },
        });

        var transitionRowId = AddTicketStageTransitionRow(ticketId, stages[0], stages[1]);

        var results = (await service.Execute(transition.Id, ticketId, transitionRowId, Guid.NewGuid())).Items;

        Assert.True(Assert.Single(results).Succeeded);
        Assert.Single(sender.Sent);
        Assert.Equal("ada@example.com", sender.Sent[0].ToEmail);
    }

    [Fact]
    public async Task Execute_SetCustomFieldEffect_AppliesThroughThePartialUpsert_WithoutClobberingOtherFields()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[1]);
        var (service, _) = BuildService();

        var untouchedFieldId = Guid.NewGuid();
        var targetFieldId = Guid.NewGuid();
        using (var context = OpenTenantContext())
        {
            var ticket = context.Ticket.Single(x => x.Id == ticketId);
            ticket.CustomFieldValues = new Dictionary<Guid, string?> { [untouchedFieldId] = "keep me" };
            context.SaveChanges();
        }

        var workflowService = GetWorkflowService();
        var transition = await workflowService.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[1], Name = "Advance" });
        await workflowService.AddEffect(transition.Id, new CreateTransitionEffectModel
        {
            EffectKind = EffectKindConstants.SetCustomField,
            Ordinal = 0,
            Config = new TransitionEffectConfigModel { CustomFieldId = targetFieldId, Value = "42" },
        });

        var transitionRowId = AddTicketStageTransitionRow(ticketId, stages[0], stages[1]);

        var results = (await service.Execute(transition.Id, ticketId, transitionRowId, Guid.NewGuid())).Items;

        Assert.True(Assert.Single(results).Succeeded);

        using (var context = OpenTenantContext())
        {
            var ticket = context.Ticket.Single(x => x.Id == ticketId);
            Assert.Equal("keep me", ticket.CustomFieldValues[untouchedFieldId]);
            Assert.Equal("42", ticket.CustomFieldValues[targetFieldId]);
        }
    }

    [Fact]
    public async Task Execute_AddNoteEffect_SetsNoteOnTheJustWrittenRow_NotAnEarlierOne()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[1]);
        var (service, _) = BuildService();

        // An earlier row, from a previous move, that must NOT be touched.
        var earlierRowId = AddTicketStageTransitionRow(ticketId, null, stages[0]);

        var workflowService = GetWorkflowService();
        var transition = await workflowService.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[1], Name = "Advance" });
        await workflowService.AddEffect(transition.Id, new CreateTransitionEffectModel
        {
            EffectKind = EffectKindConstants.AddNote,
            Ordinal = 0,
            Config = new TransitionEffectConfigModel { Value = "Automated note" },
        });

        var justWrittenRowId = AddTicketStageTransitionRow(ticketId, stages[0], stages[1]);

        var results = (await service.Execute(transition.Id, ticketId, justWrittenRowId, Guid.NewGuid())).Items;

        Assert.True(Assert.Single(results).Succeeded);

        using (var context = OpenTenantContext())
        {
            Assert.Equal("Automated note", context.TicketStageTransition.Single(x => x.Id == justWrittenRowId).Note);
            Assert.Null(context.TicketStageTransition.Single(x => x.Id == earlierRowId).Note);
        }
    }

    [Fact]
    public async Task Execute_OneEffectThrowing_DoesNotPreventALaterOrdinalEffectFromRunning_AndDoesNotThrowOutOfExecute()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[1]);
        var (service, _) = BuildService();

        var workflowService = GetWorkflowService();
        var transition = await workflowService.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[1], Name = "Advance" });

        // Ordinal 0: SetCustomField with no CustomFieldId configured -> throws inside ExecuteOne.
        await workflowService.AddEffect(transition.Id, new CreateTransitionEffectModel
        {
            EffectKind = EffectKindConstants.SetCustomField,
            Ordinal = 0,
            Config = new TransitionEffectConfigModel(),
        });

        // Ordinal 1: AddNote, must still run despite ordinal 0's failure.
        await workflowService.AddEffect(transition.Id, new CreateTransitionEffectModel
        {
            EffectKind = EffectKindConstants.AddNote,
            Ordinal = 1,
            Config = new TransitionEffectConfigModel { Value = "Still ran" },
        });

        var transitionRowId = AddTicketStageTransitionRow(ticketId, stages[0], stages[1]);

        var results = (await service.Execute(transition.Id, ticketId, transitionRowId, Guid.NewGuid())).Items;

        Assert.Equal(2, results.Count);
        Assert.False(results[0].Succeeded);
        Assert.NotNull(results[0].Error);
        Assert.True(results[1].Succeeded);

        using (var context = OpenTenantContext())
        {
            Assert.Equal("Still ran", context.TicketStageTransition.Single(x => x.Id == transitionRowId).Note);
        }
    }

    [Fact]
    public async Task Execute_CreateAssignmentEffect_RecordsTheAssignmentFromTheJob_AndRunningItAgainAddsNoSecondOne()
    {
        var (pipelineId, stages) = SeededStages();
        Guid hiredId;
        using (var context = OpenTenantContext())
            hiredId = context.PipelineStage.Single(x => x.PipelineId == pipelineId && x.Kind == StageKindConstants.Hired).Id;
        var (ticketId, jobId, _) = SeedTicket(pipelineId, hiredId);
        using (var context = OpenTenantContext())
        {
            var job = context.Job.Single(x => x.Id == jobId);
            job.StartDate = new DateTime(2026, 10, 6);
            job.DurationWeeks = 13;
            job.Facility = "Cedar Grove Medical Center";
            job.Shift = "Nights 7p-7a";
            context.SaveChanges();
        }
        var (service, _) = BuildService();
        var workflowService = GetWorkflowService();
        var transition = await workflowService.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = hiredId, Name = "Hire" });
        await workflowService.AddEffect(transition.Id, new CreateTransitionEffectModel { EffectKind = EffectKindConstants.CreateAssignment, Ordinal = 0 });
        var transitionRowId = AddTicketStageTransitionRow(ticketId, stages[0], hiredId);

        var first = (await service.Execute(transition.Id, ticketId, transitionRowId, Guid.NewGuid())).Items;
        var second = (await service.Execute(transition.Id, ticketId, transitionRowId, Guid.NewGuid())).Items;

        Assert.True(Assert.Single(first).Succeeded);
        Assert.True(Assert.Single(second).Succeeded);
        using var check = OpenTenantContext();
        var assignment = Assert.Single(check.Assignment.Where(x => x.TicketId == ticketId).ToList());
        Assert.Equal(new DateOnly(2026, 10, 6), assignment.StartDate);
        Assert.Equal(new DateOnly(2027, 1, 4), assignment.EndDate);
        Assert.Equal("Cedar Grove Medical Center", assignment.Facility);
        Assert.Equal("Nights 7p-7a", assignment.Shift);
        Assert.Null(assignment.Status);
    }

    [Fact]
    public async Task Execute_CreateAssignmentEffect_ForAJobWithoutDates_SucceedsAndCreatesNothing()
    {
        var (pipelineId, stages) = SeededStages();
        Guid hiredId;
        using (var context = OpenTenantContext())
            hiredId = context.PipelineStage.Single(x => x.PipelineId == pipelineId && x.Kind == StageKindConstants.Hired).Id;
        var (ticketId, _, _) = SeedTicket(pipelineId, hiredId);
        var (service, _) = BuildService();
        var workflowService = GetWorkflowService();
        var transition = await workflowService.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = hiredId, Name = "Hire" });
        await workflowService.AddEffect(transition.Id, new CreateTransitionEffectModel { EffectKind = EffectKindConstants.CreateAssignment, Ordinal = 0 });
        var transitionRowId = AddTicketStageTransitionRow(ticketId, stages[0], hiredId);

        var results = (await service.Execute(transition.Id, ticketId, transitionRowId, Guid.NewGuid())).Items;

        Assert.True(Assert.Single(results).Succeeded);
        using var check = OpenTenantContext();
        Assert.Empty(check.Assignment.ToList());
    }
}
