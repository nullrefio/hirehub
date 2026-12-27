using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.SavedView.Models;
using Nullref.HireHub.Services.Core.Features.SavedView.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Ticket.Services;

public class TicketServiceTests : TestBase
{
    /// <summary>The six stages TenantSeedDataService seeds, in Ordinal order:
    /// New(0) Screening(1) Interview(2) Offer(3) Hired(4) Rejected(5).</summary>
    private List<TenantEntity.PipelineStage> SeededStages()
    {
        using var context = OpenTenantContext();
        return context.PipelineStage.OrderBy(x => x.Ordinal).ToList();
    }

    private (Guid CandidateId, Guid JobId) SeedCandidateAndJob()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();
        return (candidate.Id, job.Id);
    }

    private List<TenantEntity.TicketStageTransition> TransitionsFor(Guid ticketId)
    {
        using var context = OpenTenantContext();
        return context.TicketStageTransition
            .Where(x => x.TicketId == ticketId)
            .OrderBy(x => x.OccurredAt)
            .ToList();
    }

    [Fact]
    public async Task Create_StartsOnTheFirstStageOfTheJobsPipeline()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();

        var ticket = await service.Create(new CreateTicketModel { Title = "Ada / Staff Engineer", CandidateId = candidateId, JobId = jobId });

        Assert.Equal(SeededStages()[0].Id, ticket.CurrentStageId);
    }

    [Fact]
    public async Task Create_WritesAnInitialTransitionWithNoFromStage()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();

        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var only = Assert.Single(TransitionsFor(ticket.Id));
        Assert.Null(only.FromStageId);
        Assert.Equal(SeededStages()[0].Id, only.ToStageId);
        Assert.False(only.WasSkipped);
    }

    [Fact]
    public async Task MoveStage_AdjacentForwardMove_WritesExactlyOneTransition()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var moved = await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[1].Id });

        Assert.Equal(stages[1].Id, moved.CurrentStageId);
        // One for creation, one for the move.
        var transitions = TransitionsFor(ticket.Id);
        Assert.Equal(2, transitions.Count);
        Assert.False(transitions[1].WasSkipped);
        Assert.Equal(stages[0].Id, transitions[1].FromStageId);
    }

    [Fact]
    public async Task MoveStage_JumpingStages_WritesSkipRowsForEachBypassedStage()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        // New(0) -> Offer(3) bypasses Screening(1) and Interview(2).
        await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[3].Id });

        var transitions = TransitionsFor(ticket.Id);
        var skipped = transitions.Where(x => x.WasSkipped).ToList();

        Assert.Equal(2, skipped.Count);
        Assert.Contains(skipped, x => x.ToStageId == stages[1].Id);
        Assert.Contains(skipped, x => x.ToStageId == stages[2].Id);

        // The real move lands on Offer and is not flagged as a skip.
        var real = transitions.Single(x => x.ToStageId == stages[3].Id);
        Assert.False(real.WasSkipped);
        Assert.Equal(stages[2].Id, real.FromStageId);
    }

    [Fact]
    public async Task MoveStage_BackwardMove_WritesOneTransitionAndNoSkipRows()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[3].Id });

        var before = TransitionsFor(ticket.Id).Count;
        await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[1].Id });

        var after = TransitionsFor(ticket.Id);
        Assert.Equal(before + 1, after.Count);
        Assert.False(after.Last().WasSkipped);
    }

    [Fact]
    public async Task MoveStage_UpdatesTheCurrentStageEnteredAtCache()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var moved = await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[1].Id });

        // The denormalised cache must match the transition that caused it, or the board's
        // ageing colour silently disagrees with the history.
        var last = TransitionsFor(ticket.Id).Last();
        Assert.Equal(last.OccurredAt, moved.CurrentStageEnteredAt);
    }

    [Fact]
    public async Task MoveStage_SameStage_IsANoOpAndWritesNoTransition()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[0].Id });

        Assert.Single(TransitionsFor(ticket.Id));
    }

    [Fact]
    public async Task MoveStage_StageFromAnotherPipeline_IsRejected()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        Guid foreignStageId;
        using (var context = OpenTenantContext())
        {
            var other = new TenantEntity.Pipeline { Name = "Contractor pipeline" };
            context.Pipeline.Add(other);
            var stage = new TenantEntity.PipelineStage
            {
                PipelineId = other.Id,
                Name = "Vetting",
                Ordinal = 0,
                Kind = StageKindConstants.Active,
                Milestone = StageMilestoneConstants.Screen,
            };
            context.PipelineStage.Add(stage);
            context.SaveChanges();
            foreignStageId = stage.Id;
        }

        await Assert.ThrowsAnyAsync<Exception>(
            () => service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = foreignStageId }));
    }

    [Fact]
    public async Task MoveStage_UnknownTicket_ThrowsNotFound()
    {
        var stages = SeededStages();
        var service = GetTicketService();

        await Assert.ThrowsAnyAsync<Exception>(
            () => service.MoveStage(Guid.NewGuid(), new MoveTicketStageModel { StageId = stages[4].Id }));
    }

    [Fact]
    public async Task GetHistory_ReturnsTransitionsOldestFirst()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        await service.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[1].Id });

        var history = (await service.GetHistory(ticket.Id)).Items;

        Assert.Equal(2, history.Count);
        Assert.Null(history[0].FromStageId);
        Assert.Equal(stages[1].Id, history[1].ToStageId);
        Assert.Equal(stages[1].Name, history[1].ToStageName);
    }

    [Fact]
    public async Task List_FiltersByAssignedTo()
    {
        SignInAsAdmin();
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var recruiterId = Guid.NewGuid();

        var assigned = await service.Create(new CreateTicketModel { Title = "assigned", CandidateId = candidateId, JobId = jobId, AssignedToUserId = recruiterId });
        await service.Create(new CreateTicketModel { Title = "unassigned", CandidateId = candidateId, JobId = jobId });

        var page = await service.List(new TicketListQueryModel { AssignedTo = recruiterId });

        var only = Assert.Single(page.Items);
        Assert.Equal(assigned.Id, only.Id);
    }

    [Fact]
    public async Task List_FiltersByStageId()
    {
        SignInAsAdmin();
        var (candidateId, jobId) = SeedCandidateAndJob();
        var stages = SeededStages();
        var service = GetTicketService();
        var moved = await service.Create(new CreateTicketModel { Title = "moved", CandidateId = candidateId, JobId = jobId });
        await service.Create(new CreateTicketModel { Title = "stayed", CandidateId = candidateId, JobId = jobId });
        await service.MoveStage(moved.Id, new MoveTicketStageModel { StageId = stages[1].Id });

        var page = await service.List(new TicketListQueryModel { StageId = stages[1].Id });

        Assert.Equal(moved.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task List_WithFilterAst_AppliesTheStructuredFilter()
    {
        // TIER0-CHUNK5-SPEC.md §8: FilterAst is ANDed with the ad-hoc StageId/AssignedTo/StageKind
        // fields and with ApplyVisibility, via ITicketFilterEvaluator - end to end through
        // TicketService.List rather than TicketFilterEvaluatorTests' direct-evaluator coverage.
        SignInAsAdmin();
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var recruiterId = Guid.NewGuid();
        var assigned = await service.Create(new CreateTicketModel { Title = "assigned", CandidateId = candidateId, JobId = jobId, AssignedToUserId = recruiterId });
        await service.Create(new CreateTicketModel { Title = "unassigned", CandidateId = candidateId, JobId = jobId });

        var filterAst = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.Compare,
            Field = FilterFieldConstants.AssignedToUserId,
            Operator = FilterOperatorConstants.IsNotNull,
        };
        var page = await service.List(new TicketListQueryModel { FilterAst = filterAst });

        Assert.Equal(assigned.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task List_FiltersByIntegrityFlagged()
    {
        // TIER0-CHUNK22-SPEC.md §0 Decision 15 — this filter, plus the existing GET /tickets
        // endpoint, is the whole "flagged applications" review queue this chunk builds.
        // TicketService.Create never sets IntegrityFlagged itself (Decision 10 — only
        // AnonymousApplicationService.Submit does), so it's set directly here to exercise the
        // filter in isolation.
        SignInAsAdmin();
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var flagged = await service.Create(new CreateTicketModel { Title = "flagged", CandidateId = candidateId, JobId = jobId });
        var unflagged = await service.Create(new CreateTicketModel { Title = "unflagged", CandidateId = candidateId, JobId = jobId });

        using (var context = OpenTenantContext())
        {
            var entity = context.Ticket.Single(x => x.Id == flagged.Id);
            entity.IntegrityFlagged = true;
            entity.IntegrityFlagReason = "5 applications from this IP address in the last 60 minutes.";
            context.SaveChanges();
        }

        var flaggedPage = await service.List(new TicketListQueryModel { IntegrityFlagged = true });
        Assert.Equal(flagged.Id, Assert.Single(flaggedPage.Items).Id);

        var unflaggedPage = await service.List(new TicketListQueryModel { IntegrityFlagged = false });
        Assert.Equal(unflagged.Id, Assert.Single(unflaggedPage.Items).Id);

        var allPage = await service.List(new TicketListQueryModel { IntegrityFlagged = null });
        Assert.Equal(2, allPage.Items.Count());
    }

    [Fact]
    public async Task List_WithSavedViewId_AppliesTheSavedViewsFilter()
    {
        SignInAsAdmin();
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var recruiterId = Guid.NewGuid();
        var assigned = await service.Create(new CreateTicketModel { Title = "assigned", CandidateId = candidateId, JobId = jobId, AssignedToUserId = recruiterId });
        await service.Create(new CreateTicketModel { Title = "unassigned", CandidateId = candidateId, JobId = jobId });

        var savedViewService = GetService<SavedViewService>();
        var view = await savedViewService.Create(new CreateSavedViewModel
        {
            Name = "Assigned Only",
            ShareScope = SavedViewShareScopeConstants.Private,
            Subject = SavedViewSubjectConstants.TicketBoard,
            FilterAst = new FilterNodeModel
            {
                NodeType = FilterNodeTypeConstants.Compare,
                Field = FilterFieldConstants.AssignedToUserId,
                Operator = FilterOperatorConstants.IsNotNull,
            },
        });

        var page = await service.List(new TicketListQueryModel { SavedViewId = view.Id });

        Assert.Equal(assigned.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task List_WithSavedViewIdForATenantSharedViewOwnedBySomeoneElse_AppliesTheFilter()
    {
        // A Tenant-shared SavedView must be usable by List for every caller, not only its owner
        // (SavedViewShareScopeConstants.Tenant - TIER0-CHUNK5-SPEC.md §0 Decision 6), even though
        // only the owner may Update/Delete it (see SavedViewServiceTests).
        SignInAsAdmin();
        var savedViewService = GetService<SavedViewService>();
        var view = await savedViewService.Create(new CreateSavedViewModel
        {
            Name = "Shared",
            ShareScope = SavedViewShareScopeConstants.Tenant,
            Subject = SavedViewSubjectConstants.TicketBoard,
            FilterAst = new FilterNodeModel
            {
                NodeType = FilterNodeTypeConstants.Compare,
                Field = FilterFieldConstants.AssignedToUserId,
                Operator = FilterOperatorConstants.IsNotNull,
            },
        });

        SignInAsAdmin();
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var recruiterId = Guid.NewGuid();
        var assigned = await service.Create(new CreateTicketModel { Title = "assigned", CandidateId = candidateId, JobId = jobId, AssignedToUserId = recruiterId });
        await service.Create(new CreateTicketModel { Title = "unassigned", CandidateId = candidateId, JobId = jobId });

        var page = await service.List(new TicketListQueryModel { SavedViewId = view.Id });

        Assert.Equal(assigned.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task List_WithSavedViewIdForSomeoneElsesPrivateView_ThrowsKeyNotFoundException()
    {
        SignInAsAdmin();
        var savedViewService = GetService<SavedViewService>();
        var theirs = await savedViewService.Create(new CreateSavedViewModel
        {
            Name = "Their Private",
            ShareScope = SavedViewShareScopeConstants.Private,
            Subject = SavedViewSubjectConstants.TicketBoard,
            FilterAst = new FilterNodeModel
            {
                NodeType = FilterNodeTypeConstants.Compare,
                Field = FilterFieldConstants.AssignedToUserId,
                Operator = FilterOperatorConstants.IsNotNull,
            },
        });

        SignInAsAdmin();
        var service = GetTicketService();

        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.List(new TicketListQueryModel { SavedViewId = theirs.Id }));
    }

    [Fact]
    public async Task List_WithSavedViewIdThatDoesNotExist_ThrowsKeyNotFoundException()
    {
        SignInAsAdmin();
        var service = GetTicketService();

        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.List(new TicketListQueryModel { SavedViewId = Guid.NewGuid() }));
    }

    [Fact]
    public async Task List_WithBothFilterAstAndSavedViewId_ThrowsRequestValidationException()
    {
        // query.Validate() runs before any DB access - proven directly (no service needed) in
        // TicketListQueryModelTests; this proves TicketService.List actually calls it.
        SignInAsAdmin();
        var service = GetTicketService();

        await Assert.ThrowsAsync<RequestValidationException>(() => service.List(new TicketListQueryModel
        {
            FilterAst = new FilterNodeModel { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.AssignedToUserId, Operator = FilterOperatorConstants.IsNotNull },
            SavedViewId = Guid.NewGuid(),
        }));
    }

    [Fact]
    public async Task Create_ThenUpdate_RoundTripsCustomFieldValues()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();

        Guid customFieldId;
        using (var context = OpenTenantContext())
        {
            var field = new TenantEntity.CustomField { Name = "LinkedIn URL", Type = CustomFieldTypeConstants.Text, DisplayOrder = 1 };
            context.CustomField.Add(field);
            context.SaveChanges();
            customFieldId = field.Id;
        }

        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel
        {
            Title = "t",
            CandidateId = candidateId,
            JobId = jobId,
            CustomFieldValues = new Dictionary<Guid, string?> { [customFieldId] = "https://linkedin.com/in/ada" },
        });

        Assert.Equal("https://linkedin.com/in/ada", Assert.Single(ticket.CustomFieldValues).Value);

        var updated = await service.Update(ticket.Id, new UpdateTicketModel
        {
            Title = ticket.Title,
            CustomFieldValues = new Dictionary<Guid, string?> { [customFieldId] = "https://linkedin.com/in/ada-lovelace" },
        });

        Assert.Equal("https://linkedin.com/in/ada-lovelace", Assert.Single(updated.CustomFieldValues).Value);

        // Round-trips through a fresh Get too, not just the Update return value.
        var fetched = await service.Get(ticket.Id);
        Assert.Equal("https://linkedin.com/in/ada-lovelace", Assert.Single(fetched.CustomFieldValues).Value);
    }

    [Fact]
    public async Task Update_IsAPartialUpsert_AndAnEmptyValueClearsWithoutRemovingTheKey()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();

        Guid fieldA, fieldB;
        using (var context = OpenTenantContext())
        {
            var a = new TenantEntity.CustomField { Name = "A", Type = CustomFieldTypeConstants.Text, DisplayOrder = 1 };
            var b = new TenantEntity.CustomField { Name = "B", Type = CustomFieldTypeConstants.Text, DisplayOrder = 2 };
            context.CustomField.AddRange(a, b);
            context.SaveChanges();
            (fieldA, fieldB) = (a.Id, b.Id);
        }

        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel
        {
            Title = "t",
            CandidateId = candidateId,
            JobId = jobId,
            CustomFieldValues = new Dictionary<Guid, string?> { [fieldA] = "alpha", [fieldB] = "beta" },
        });

        // Send only fieldA, cleared. fieldB must survive untouched; fieldA must keep its key.
        var updated = await service.Update(ticket.Id, new UpdateTicketModel
        {
            Title = ticket.Title,
            CustomFieldValues = new Dictionary<Guid, string?> { [fieldA] = "" },
        });

        Assert.True(updated.CustomFieldValues.ContainsKey(fieldA));
        Assert.Null(updated.CustomFieldValues[fieldA]);
        Assert.Equal("beta", updated.CustomFieldValues[fieldB]);
    }

    [Fact]
    public async Task ListBoard_JobScopedCallerSeesOnlyTheGrantedJobsTickets()
    {
        var (candidateId, jobAId) = SeedCandidateAndJob();
        Guid jobBId;
        using (var context = OpenTenantContext())
        {
            var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var jobB = new TenantEntity.Job { Title = "Other req", PipelineId = pipelineId };
            context.Job.Add(jobB);
            context.SaveChanges();
            jobBId = jobB.Id;
        }

        // Seed both jobs' tickets as an unauthenticated/no-permission caller so Create itself
        // isn't blocked by anything (TicketService.Create has no authorization check).
        var seedingService = GetTicketService();
        var ticketA = await seedingService.Create(new CreateTicketModel { Title = "A", CandidateId = candidateId, JobId = jobAId });
        await seedingService.Create(new CreateTicketModel { Title = "B", CandidateId = candidateId, JobId = jobBId });

        var callerId = SignInAsUserWithPermissions(); // no tenant-wide ViewKanbanBoard
        using (var context = OpenTenantContext())
        {
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobAId, JobRole = JobRoleConstants.Interviewer, UserId = callerId });
            context.SaveChanges();
        }

        var service = GetTicketService();
        var board = (await service.ListBoard()).Items;

        var only = Assert.Single(board);
        Assert.Equal(ticketA.Id, only.Id);
    }

    [Fact]
    public async Task ListBoard_TenantWideCallerSeesEveryJobsTickets_Unchanged()
    {
        var (candidateId, jobAId) = SeedCandidateAndJob();
        Guid jobBId;
        using (var context = OpenTenantContext())
        {
            var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var jobB = new TenantEntity.Job { Title = "Other req", PipelineId = pipelineId };
            context.Job.Add(jobB);
            context.SaveChanges();
            jobBId = jobB.Id;
        }

        var seedingService = GetTicketService();
        await seedingService.Create(new CreateTicketModel { Title = "A", CandidateId = candidateId, JobId = jobAId });
        await seedingService.Create(new CreateTicketModel { Title = "B", CandidateId = candidateId, JobId = jobBId });

        SignInAsAdmin();
        var service = GetTicketService();
        var board = (await service.ListBoard()).Items;

        Assert.Equal(2, board.Count);
    }

    [Fact]
    public async Task CustomFieldValues_OmitsConfidentialFieldEntries_ForACallerWithoutViewConfidentialFields()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();

        Guid confidentialFieldId, openFieldId;
        using (var context = OpenTenantContext())
        {
            var confidential = new TenantEntity.CustomField { Name = "Salary expectation", Type = CustomFieldTypeConstants.Text, DisplayOrder = 1, IsConfidential = true };
            var open = new TenantEntity.CustomField { Name = "LinkedIn URL", Type = CustomFieldTypeConstants.Text, DisplayOrder = 2 };
            context.CustomField.AddRange(confidential, open);
            context.SaveChanges();
            (confidentialFieldId, openFieldId) = (confidential.Id, open.Id);
        }

        var seedingService = GetTicketService();
        var ticket = await seedingService.Create(new CreateTicketModel
        {
            Title = "t",
            CandidateId = candidateId,
            JobId = jobId,
            CustomFieldValues = new Dictionary<Guid, string?> { [confidentialFieldId] = "200k", [openFieldId] = "https://linkedin.com/in/ada" },
        });

        SignInAsUserWithPermissions(); // no ViewConfidentialFields
        var restrictedService = GetTicketService();
        var restricted = await restrictedService.Get(ticket.Id);
        Assert.False(restricted.CustomFieldValues.ContainsKey(confidentialFieldId));
        Assert.True(restricted.CustomFieldValues.ContainsKey(openFieldId));

        SignInAsUserWithPermissions(PermissionConstants.ViewConfidentialFields);
        var privilegedService = GetTicketService();
        var privileged = await privilegedService.Get(ticket.Id);
        Assert.True(privileged.CustomFieldValues.ContainsKey(confidentialFieldId));
        Assert.Equal("200k", privileged.CustomFieldValues[confidentialFieldId]);
    }

    [Fact]
    public async Task Update_IgnoresConfidentialFieldValues_ForACallerWithoutViewConfidentialFields()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();

        Guid confidentialFieldId, openFieldId;
        using (var context = OpenTenantContext())
        {
            var confidential = new TenantEntity.CustomField { Name = "Desired compensation", Type = CustomFieldTypeConstants.Numeric, DisplayOrder = 1, IsConfidential = true };
            var open = new TenantEntity.CustomField { Name = "LinkedIn URL", Type = CustomFieldTypeConstants.Text, DisplayOrder = 2 };
            context.CustomField.AddRange(confidential, open);
            context.SaveChanges();
            (confidentialFieldId, openFieldId) = (confidential.Id, open.Id);
        }

        var ticket = await GetTicketService().Create(new CreateTicketModel
        {
            Title = "t",
            CandidateId = candidateId,
            JobId = jobId,
            CustomFieldValues = new Dictionary<Guid, string?> { [confidentialFieldId] = "90000" },
        });

        // The staff UI never receives the confidential value for this caller, so it saves it back as null.
        SignInAsUserWithPermissions(); // no ViewConfidentialFields
        await GetTicketService().Update(ticket.Id, new UpdateTicketModel
        {
            Title = "t",
            CustomFieldValues = new Dictionary<Guid, string?> { [confidentialFieldId] = null, [openFieldId] = "https://linkedin.com/in/ada" },
        });

        SignInAsUserWithPermissions(PermissionConstants.ViewConfidentialFields);
        var privileged = await GetTicketService().Get(ticket.Id);
        Assert.Equal("90000", privileged.CustomFieldValues[confidentialFieldId]);
        Assert.Equal("https://linkedin.com/in/ada", privileged.CustomFieldValues[openFieldId]);
    }

    [Fact]
    public async Task Delete_RemovesTicket()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        await service.Delete(ticket.Id);

        // Decision 5's query filter, not real removal, is what makes this still true — see the
        // tombstone tests below for what actually happens to the row underneath.
        await Assert.ThrowsAnyAsync<Exception>(() => service.Get(ticket.Id));
    }

    // TIER0-CHUNK21-SPEC.md §0 Decisions 2/4/5/9, §7, §11 — TicketService.Delete now tombstones
    // instead of hard-deleting.

    [Fact]
    public async Task Delete_TombstonesTheTicket_RowAndStageHistorySurviveUnderneath()
    {
        var callerId = SignInAsAdmin();
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        await service.Delete(ticket.Id);

        using var context = OpenTenantContext();
        var entity = context.Ticket.IgnoreQueryFilters().Single(x => x.Id == ticket.Id);
        Assert.True(entity.IsDeleted);
        Assert.NotNull(entity.DeletedAt);
        Assert.Equal(callerId, entity.DeletedByUserId);

        // The transition log is untouched — this is the whole point (Decision 2/3): the old
        // hard-delete removed every TicketStageTransition row for the ticket; tombstoning must
        // not.
        Assert.NotEmpty(context.TicketStageTransition.Where(x => x.TicketId == ticket.Id));
    }

    [Fact]
    public async Task Delete_QueryFilterHidesTheTombstonedTicketFromOrdinaryQueries()
    {
        SignInAsAdmin();
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        await service.Create(new CreateTicketModel { Title = "still here", CandidateId = candidateId, JobId = jobId });

        await service.Delete(ticket.Id);

        // The board and List both go through the same HasQueryFilter — this is Decision 5's own
        // "no per-call-site .Where(...) to remember" claim, proven end to end rather than just
        // asserted in a doc comment.
        var board = (await service.ListBoard()).Items;
        Assert.DoesNotContain(board, x => x.Id == ticket.Id);

        var page = await service.List(new TicketListQueryModel());
        Assert.DoesNotContain(page.Items, x => x.Id == ticket.Id);
    }

    [Fact]
    public async Task Delete_OnAnAlreadyTombstonedTicket_IsANoOp()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        await service.Delete(ticket.Id);

        using (var context = OpenTenantContext())
        {
            Assert.Single(context.AuditEntry.Where(x => x.SubjectId == ticket.Id));
        }

        // No exception, and no second AuditEntry row — a second Delete of an already-tombstoned
        // ticket is defined as a no-op (TIER0-CHUNK21-SPEC.md §7's own comment/§11's test list).
        await service.Delete(ticket.Id);

        using (var context = OpenTenantContext())
        {
            Assert.Single(context.AuditEntry.Where(x => x.SubjectId == ticket.Id));
        }
    }

    [Fact]
    public async Task Delete_WritesExactlyOneAuditEntry()
    {
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        await service.Delete(ticket.Id);

        using var context = OpenTenantContext();
        var entry = Assert.Single(context.AuditEntry.Where(x => x.SubjectId == ticket.Id));
        Assert.Equal(AuditSubjectTypeConstants.Ticket, entry.SubjectType);
        Assert.Equal(AuditActionConstants.Delete, entry.Action);
        Assert.Equal(AuditResultConstants.Success, entry.Result);
    }

    [Fact]
    public async Task Delete_NeverChecksLegalHold_ATicketUnderAnOpenHoldStillTombstonesSuccessfully()
    {
        // Decision 9: the interactive delete endpoint deliberately does not check LegalHold —
        // tombstoning destroys nothing a hold needs to protect against. Hold enforcement is the
        // purge worker's own job (a later session, not this one).
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        using (var context = OpenTenantContext())
        {
            context.LegalHold.Add(new TenantEntity.LegalHold
            {
                Scope = LegalHoldScopeConstants.Ticket,
                ScopeId = ticket.Id,
                OpenedByUserId = Guid.NewGuid(),
                MatterRef = "EEOC Charge 2026-1234",
            });
            context.SaveChanges();
        }

        await service.Delete(ticket.Id);

        using var verifyContext = OpenTenantContext();
        var entity = verifyContext.Ticket.IgnoreQueryFilters().Single(x => x.Id == ticket.Id);
        Assert.True(entity.IsDeleted);
    }

    [Fact]
    public async Task Delete_CascadedOfferAndTicketEmailRows_SurviveTheDelete()
    {
        // TIER0-CHUNK21-SPEC.md §0 Decision 3 — before this chunk, TicketService.Delete's hard
        // delete cascaded (OnDelete(DeleteBehavior.Cascade)) onto Offer/TicketEmail and destroyed
        // them along with the Ticket. This is the regression test proving that no longer happens.
        var (candidateId, jobId) = SeedCandidateAndJob();
        var service = GetTicketService();
        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        Guid offerId, emailId;
        using (var context = OpenTenantContext())
        {
            var offer = new TenantEntity.Offer
            {
                TicketId = ticket.Id,
                CompensationAmount = 150000m,
                StartDate = DateTime.UtcNow.AddDays(30),
            };
            context.Offer.Add(offer);

            var email = new TenantEntity.TicketEmail
            {
                TicketId = ticket.Id,
                ToEmail = "ada@example.com",
                Subject = "Update on your application",
                Body = "Thanks for applying.",
                SentByUserId = Guid.NewGuid(),
                SentAt = DateTime.UtcNow,
            };
            context.TicketEmail.Add(email);

            context.SaveChanges();
            (offerId, emailId) = (offer.Id, email.Id);
        }

        await service.Delete(ticket.Id);

        using var verifyContext = OpenTenantContext();
        Assert.True(verifyContext.Offer.Any(x => x.Id == offerId));
        Assert.True(verifyContext.TicketEmail.Any(x => x.Id == emailId));
    }
}
