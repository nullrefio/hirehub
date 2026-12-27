using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Services;
using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.Submittal;

/// <summary>
/// Chunk 58c: duplicate / ownership protection. A candidate (the same record, or another record with the same email) already submitted to the same client inside <c>Company.SubmittalOwnershipDays</c> is reported with the sentence
/// the dialog shows; a withdrawn submittal does not count; a facility of the same client does; <c>Company.BlockDuplicateSubmittals</c> turns the warning into the workflow engine's 422 for a move into Submitted-to-client and for
/// recording a submittal by hand.
/// </summary>
public class SubmittalDuplicateTests : BoardSignalsTestBase
{
    private sealed record Setup(World World, Guid ClientId, Guid FacilityA, Guid FacilityB, Guid JobB, Guid Devon);

    /// <summary>Mercy Health with two facilities. The world's job is at facility A; a second job is at facility B. Devon Pike is a recruiter.</summary>
    private Setup Seed(bool confidentialJobA = false)
    {
        var world = SeedWorld(confidentialJob: confidentialJobA, jobTitle: "Ortiz ICU");
        var jobB = SeedJob(world, title: "Step-down RN");
        using var context = OpenTenantContext();
        var client = new TenantEntity.Client { Name = "Mercy Health" };
        context.Client.Add(client);
        var a = new TenantEntity.Facility { ClientId = client.Id, Name = "Mercy General" };
        var b = new TenantEntity.Facility { ClientId = client.Id, Name = "Mercy North" };
        context.Facility.AddRange(a, b);
        context.Job.Single(x => x.Id == world.JobId).FacilityId = a.Id;
        context.Job.Single(x => x.Id == jobB).FacilityId = b.Id;
        var devon = new TenantEntity.UserAccount { FirstName = "Devon", LastName = "Pike", Email = $"devon.{Guid.NewGuid():N}@acme.test", IsActive = true };
        context.UserAccount.Add(devon);
        context.SaveChanges();
        return new Setup(world, client.Id, a.Id, b.Id, jobB, devon.UserId);
    }

    private void Company(int days = 90, bool block = false)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault();
        if (company == null)
            context.Company.Add(new TenantEntity.Company { Name = "Acme", SubmittalOwnershipDays = days, BlockDuplicateSubmittals = block });
        else
        {
            company.SubmittalOwnershipDays = days;
            company.BlockDuplicateSubmittals = block;
        }

        context.SaveChanges();
    }

    private Guid Candidate(string first, string? email)
    {
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate { FirstName = first, LastName = "Nurse", Email = email };
        context.Candidate.Add(candidate);
        context.SaveChanges();
        return candidate.Id;
    }

    private Guid Submit(Guid ticketId, Guid by, DateTime at, SubmittalStatusConstants status = SubmittalStatusConstants.Sent)
    {
        using var context = OpenTenantContext();
        var submittal = new TenantEntity.Submittal { TicketId = ticketId, SubmittedAt = at, SubmittedByUserId = by, Status = status };
        context.Submittal.Add(submittal);
        context.SaveChanges();
        return submittal.Id;
    }

    private async Task<SubmittalDuplicateCheckModel> Find(Guid ticketId, DateTime now, int days = 90)
    {
        using var context = OpenTenantContext();
        return await SubmittalDuplicates.Find(context, ticketId, now, days, visibility: null);
    }

    // ---- the match

    [Fact]
    public async Task TheSameCandidateAtAnotherFacilityOfTheSameClient_IsReported_WithTheSentenceTheDialogShows()
    {
        var s = Seed();
        var candidate = Candidate("Ana", "ana@x.test");
        var first = SeedTicket(s.World, candidateId: candidate);
        var second = SeedTicket(s.World, jobId: s.JobB, candidateId: candidate);
        Submit(first, s.Devon, new DateTime(2026, 9, 12, 14, 0, 0, DateTimeKind.Utc));

        var result = await Find(second, Now);

        var item = Assert.Single(result.Items);
        Assert.Equal("Already submitted to Mercy Health by Devon Pike on 12 Sep (Ortiz ICU job)", item.Message);
        Assert.False(item.MatchedByEmail);
        Assert.Equal("Mercy General", item.FacilityName);
        Assert.Equal("Mercy Health", result.ClientName);
        Assert.Equal(s.ClientId, result.ClientId);
    }

    [Fact]
    public async Task AnotherRecordWithTheSameEmail_IsReported_IgnoringCaseAndSpaces_ButTwoBlankEmailsDoNot()
    {
        var s = Seed();
        var old = Candidate("Ana", "Ana@X.test");
        var dupe = Candidate("Anna", " ana@x.TEST ");
        var blankA = Candidate("Bea", null);
        var blankB = Candidate("Bo", "  ");
        Submit(SeedTicket(s.World, candidateId: old), s.Devon, Now.AddDays(-5));
        Submit(SeedTicket(s.World, candidateId: blankA), s.Devon, Now.AddDays(-5));

        var byEmail = await Find(SeedTicket(s.World, jobId: s.JobB, candidateId: dupe), Now);
        var blank = await Find(SeedTicket(s.World, jobId: s.JobB, candidateId: blankB), Now);

        var item = Assert.Single(byEmail.Items);
        Assert.True(item.MatchedByEmail);
        Assert.EndsWith(", under another record with the same email", item.Message);
        Assert.Empty(blank.Items);
    }

    [Fact]
    public async Task AnotherCandidateOrAnotherClient_IsNotReported()
    {
        var s = Seed();
        var ana = Candidate("Ana", "ana@x.test");
        var bea = Candidate("Bea", "bea@x.test");
        Submit(SeedTicket(s.World, candidateId: ana), s.Devon, Now.AddDays(-5));

        Guid otherJob;
        using (var context = OpenTenantContext())
        {
            var other = new TenantEntity.Client { Name = "Other Health" };
            var facility = new TenantEntity.Facility { ClientId = other.Id, Name = "Other General" };
            context.Client.Add(other);
            context.Facility.Add(facility);
            context.SaveChanges();
            otherJob = SeedJob(s.World, title: "Other job");
            context.Job.Single(x => x.Id == otherJob).FacilityId = facility.Id;
            context.SaveChanges();
        }

        Assert.Empty((await Find(SeedTicket(s.World, jobId: s.JobB, candidateId: bea), Now)).Items);
        Assert.Empty((await Find(SeedTicket(s.World, jobId: otherJob, candidateId: ana), Now)).Items);
    }

    [Fact]
    public async Task AJobWithoutAFacility_HasNoClientToProtect()
    {
        var s = Seed();
        var ana = Candidate("Ana", "ana@x.test");
        var loose = SeedJob(s.World, title: "Loose job");
        Submit(SeedTicket(s.World, candidateId: ana), s.Devon, Now.AddDays(-5));

        var result = await Find(SeedTicket(s.World, jobId: loose, candidateId: ana), Now);

        Assert.Empty(result.Items);
        Assert.Null(result.ClientId);
    }

    // ---- the window and the statuses

    [Fact]
    public async Task TheWindowIsInclusive_AndFollowsTheCompanysDays()
    {
        var s = Seed();
        var ana = Candidate("Ana", "ana@x.test");
        var old = SeedTicket(s.World, candidateId: ana);
        var probe = SeedTicket(s.World, jobId: s.JobB, candidateId: ana);
        Submit(old, s.Devon, Now.AddDays(-90));

        Assert.Single((await Find(probe, Now, days: 90)).Items);
        Assert.Empty((await Find(probe, Now.AddSeconds(1), days: 90)).Items);
        Assert.Empty((await Find(probe, Now, days: 30)).Items);
        Assert.Single((await Find(probe, Now.AddDays(10), days: 100)).Items);
    }

    [Fact]
    public async Task AWithdrawnSubmittalDoesNotCount_AClientsDeclineDoes()
    {
        var s = Seed();
        var ana = Candidate("Ana", "ana@x.test");
        var bea = Candidate("Bea", "bea@x.test");
        Submit(SeedTicket(s.World, candidateId: ana), s.Devon, Now.AddDays(-3), SubmittalStatusConstants.Withdrawn);
        Submit(SeedTicket(s.World, candidateId: bea), s.Devon, Now.AddDays(-3), SubmittalStatusConstants.Declined);

        Assert.Empty((await Find(SeedTicket(s.World, jobId: s.JobB, candidateId: ana), Now)).Items);
        Assert.Single((await Find(SeedTicket(s.World, jobId: s.JobB, candidateId: bea), Now)).Items);
    }

    [Fact]
    public async Task SeveralMatches_AreNewestFirst_AndCapped()
    {
        var s = Seed();
        var ana = Candidate("Ana", "ana@x.test");
        var ticket = SeedTicket(s.World, candidateId: ana);
        for (var i = 1; i <= 7; i++)
            Submit(ticket, s.Devon, Now.AddDays(-i));
        var probe = SeedTicket(s.World, jobId: s.JobB, candidateId: ana);

        var items = (await Find(probe, Now)).Items;

        Assert.Equal(SubmittalDuplicates.MaxMatches, items.Count);
        Assert.Equal(Now.AddDays(-1), items[0].SubmittedAt);
        Assert.All(items, x => Assert.False(x.IsThisTicket));
    }

    [Fact]
    public async Task ASubmittalOfTheTicketItself_IsMarkedSoTheDrawerDoesNotWarnAboutItsOwnList()
    {
        var s = Seed();
        var ana = Candidate("Ana", "ana@x.test");
        var own = SeedTicket(s.World, candidateId: ana);
        var other = SeedTicket(s.World, jobId: s.JobB, candidateId: ana);
        Submit(own, s.Devon, Now.AddDays(-2));
        Submit(other, s.Devon, Now.AddDays(-3));

        var items = (await Find(own, Now)).Items;

        Assert.Equal([true, false], items.Select(x => x.IsThisTicket));
    }

    // ---- the service

    [Fact]
    public async Task CheckDuplicates_ReportsTheWindowAndWhetherTheCompanyBlocks()
    {
        SignInAsAdmin();
        var s = Seed();
        var ana = Candidate("Ana", "ana@x.test");
        Submit(SeedTicket(s.World, candidateId: ana), s.Devon, DateTime.UtcNow.AddDays(-4));
        var probe = SeedTicket(s.World, jobId: s.JobB, candidateId: ana);
        var service = GetSubmittalService();

        var warn = await service.CheckDuplicates(probe);
        Assert.Equal((90, false, false), (warn.OwnershipDays, warn.BlockDuplicates, warn.IsBlocked));
        Assert.Single(warn.Items);

        Company(days: 30, block: true);
        var blocked = await service.CheckDuplicates(probe);
        Assert.Equal((30, true, true), (blocked.OwnershipDays, blocked.BlockDuplicates, blocked.IsBlocked));

        Company(days: 2, block: true);
        var outside = await service.CheckDuplicates(probe);
        Assert.Equal((true, false), (outside.BlockDuplicates, outside.IsBlocked));
        Assert.Empty(outside.Items);
    }

    [Fact]
    public async Task CheckDuplicates_LeavesOutTheTitleOfAConfidentialJob_ForSomeoneWhoCannotSeeIt_AndIsNotFoundForAHiddenTicket()
    {
        SignInAsAdmin();
        var s = Seed(confidentialJobA: true);
        var ana = Candidate("Ana", "ana@x.test");
        Submit(SeedTicket(s.World, candidateId: ana), s.Devon, DateTime.UtcNow.AddDays(-4));
        var probe = SeedTicket(s.World, jobId: s.JobB, candidateId: ana);
        var service = GetSubmittalService();

        var admin = Assert.Single((await service.CheckDuplicates(probe)).Items);
        Assert.Equal("Ortiz ICU", admin.JobTitle);

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);
        var other = Assert.Single((await service.CheckDuplicates(probe)).Items);
        Assert.Null(other.JobTitle);
        Assert.Contains("(a confidential job)", other.Message);
        Assert.DoesNotContain("Ortiz ICU", other.Message);

        var hidden = SeedTicket(s.World, candidateId: ana);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.CheckDuplicates(hidden));
    }

    [Fact]
    public async Task Create_WarnsOnly_ByDefault_AndRecordsTheSecondSubmittal()
    {
        SignInAsAdmin();
        var s = Seed();
        var ana = Candidate("Ana", "ana@x.test");
        Submit(SeedTicket(s.World, candidateId: ana), s.Devon, DateTime.UtcNow.AddDays(-4));
        var probe = SeedTicket(s.World, jobId: s.JobB, candidateId: ana);

        var created = await GetSubmittalService().Create(probe, new SubmittalDetailsModel());

        Assert.Equal(probe, created.TicketId);
    }

    [Fact]
    public async Task Create_WithTheSwitchOn_IsRefusedByTheWorkflowEngine_AndWritesNothing()
    {
        SignInAsAdmin();
        var s = Seed();
        Company(block: true);
        var ana = Candidate("Ana", "ana@x.test");
        Submit(SeedTicket(s.World, candidateId: ana), s.Devon, DateTime.UtcNow.AddDays(-4));
        var probe = SeedTicket(s.World, jobId: s.JobB, candidateId: ana);

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => GetSubmittalService().Create(probe, new SubmittalDetailsModel()));

        Assert.Equal("transition_rule_failed", ex.Code);
        Assert.Contains("Already submitted to Mercy Health by Devon Pike", ex.Message);
        Assert.Contains("blocked for 90 days", ex.Message);
        using var context = OpenTenantContext();
        Assert.Equal(1, context.Submittal.Count());
    }

    [Fact]
    public async Task Create_WithTheSwitchOn_StillAllowsTheFirstSubmittal_AndOnePastTheWindowOrWithdrawn()
    {
        SignInAsAdmin();
        var s = Seed();
        Company(days: 30, block: true);
        var fresh = Candidate("Ana", "ana@x.test");
        var stale = Candidate("Bea", "bea@x.test");
        var pulled = Candidate("Cy", "cy@x.test");
        Submit(SeedTicket(s.World, candidateId: stale), s.Devon, DateTime.UtcNow.AddDays(-31));
        Submit(SeedTicket(s.World, candidateId: pulled), s.Devon, DateTime.UtcNow.AddDays(-2), SubmittalStatusConstants.Withdrawn);
        var service = GetSubmittalService();

        foreach (var candidate in new[] { fresh, stale, pulled })
            await service.Create(SeedTicket(s.World, jobId: s.JobB, candidateId: candidate), new SubmittalDetailsModel());

        using var context = OpenTenantContext();
        Assert.Equal(5, context.Submittal.Count());
    }

    // ---- the workflow engine

    private Guid AddSubmittedStage(World world)
    {
        using var context = OpenTenantContext();
        var stage = new TenantEntity.PipelineStage { PipelineId = world.PipelineId, Name = "Submitted to client", Ordinal = 12, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.ClientSubmitted };
        context.PipelineStage.Add(stage);
        context.SaveChanges();
        return stage.Id;
    }

    [Fact]
    public async Task AMoveIntoSubmittedToClient_IsRefusedWithTheSwitchOn_AndAllowedWithItOff()
    {
        SignInAsAdmin();
        var s = Seed();
        var submitted = AddSubmittedStage(s.World);
        var ana = Candidate("Ana", "ana@x.test");
        Submit(SeedTicket(s.World, candidateId: ana), s.Devon, DateTime.UtcNow.AddDays(-4));
        var probe = SeedTicket(s.World, jobId: s.JobB, candidateId: ana);

        Company(block: true);
        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => GetTicketService().MoveStage(probe, new MoveTicketStageModel { StageId = submitted }));
        Assert.Equal("transition_rule_failed", ex.Code);
        Assert.Contains("Already submitted to Mercy Health by Devon Pike", ex.Message);

        Company(block: false);
        var moved = await GetTicketService().MoveStage(probe, new MoveTicketStageModel { StageId = submitted });
        Assert.Equal(submitted, moved.CurrentStageId);
    }

    [Fact]
    public async Task TheEvaluator_AppliesTheDuplicatePolicy_OnlyToTheSubmittedMilestone_AndOnlyWithTheSwitchOn()
    {
        SignInAsAdmin();
        var s = Seed();
        var ana = Candidate("Ana", "ana@x.test");
        Submit(SeedTicket(s.World, candidateId: ana), s.Devon, DateTime.UtcNow.AddDays(-4));
        var probe = SeedTicket(s.World, jobId: s.JobB, candidateId: ana);
        var evaluator = GetEnforcingTransitionRuleEvaluationService();

        Assert.True((await evaluator.EvaluateCompanyPolicies(probe, StageMilestoneConstants.ClientSubmitted)).Passed);
        Assert.True((await evaluator.EvaluateDuplicateSubmittalPolicy(probe)).Passed);

        Company(block: true);
        Assert.False((await evaluator.EvaluateCompanyPolicies(probe, StageMilestoneConstants.ClientSubmitted)).Passed);
        Assert.False((await evaluator.EvaluateDuplicateSubmittalPolicy(probe)).Passed);
        Assert.True((await evaluator.EvaluateCompanyPolicies(probe, StageMilestoneConstants.Offer)).Passed);
        Assert.True((await evaluator.EvaluateCompanyPolicies(probe, StageMilestoneConstants.Screen)).Passed);
    }

    [Fact]
    public async Task AvailableTransitions_ListsTheSubmittedStageUnavailableWithTheReason_WhileTheSwitchIsOn()
    {
        SignInAsAdmin();
        var s = Seed();
        var submitted = AddSubmittedStage(s.World);
        Guid before;
        using (var context = OpenTenantContext())
        {
            // The stage right before it, so the default workflow offers the move at all.
            var stage = new TenantEntity.PipelineStage { PipelineId = s.World.PipelineId, Name = "Credential check", Ordinal = 11, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Screen };
            context.PipelineStage.Add(stage);
            context.SaveChanges();
            before = stage.Id;
        }

        var ana = Candidate("Ana", "ana@x.test");
        Submit(SeedTicket(s.World, candidateId: ana), s.Devon, DateTime.UtcNow.AddDays(-4));
        var probe = SeedTicket(s.World, stageId: before, jobId: s.JobB, candidateId: ana);

        Company(block: true);
        var blocked = (await GetTicketService().GetAvailableTransitions(probe)).Items.Single(x => x.StageId == submitted);
        Assert.False(blocked.IsAvailable);
        Assert.Contains(blocked.DisabledReasons, x => x.StartsWith("Already submitted to Mercy Health"));

        Company(block: false);
        Assert.True((await GetTicketService().GetAvailableTransitions(probe)).Items.Single(x => x.StageId == submitted).IsAvailable);
    }
}

public class SubmittalDuplicateRulesTests
{
    [Theory]
    [InlineData(SubmittalStatusConstants.Sent, true)]
    [InlineData(SubmittalStatusConstants.ClientReviewing, true)]
    [InlineData(SubmittalStatusConstants.InterviewRequested, true)]
    [InlineData(SubmittalStatusConstants.Declined, true)]
    [InlineData(SubmittalStatusConstants.Accepted, true)]
    [InlineData(SubmittalStatusConstants.Withdrawn, false)]
    public void OnlyAWithdrawnSubmittalIsIgnored(SubmittalStatusConstants status, bool counts)
        => Assert.Equal(counts, SubmittalDuplicateRules.Counts(status));

    [Fact]
    public void Cutoff_IsTheWindowBeforeNow()
        => Assert.Equal(new DateTime(2026, 7, 2, 12, 0, 0, DateTimeKind.Utc), SubmittalDuplicateRules.Cutoff(new DateTime(2026, 9, 30, 12, 0, 0, DateTimeKind.Utc), 90));

    [Theory]
    [InlineData("  Ana@X.test ", "ana@x.test")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void NormalizeEmail_TrimsLowersAndTreatsBlankAsNone(string? email, string? expected)
        => Assert.Equal(expected, SubmittalDuplicateRules.NormalizeEmail(email));

    [Fact]
    public void Message_ReadsLikeTheDialogSentence_AndAddsTheYearOnlyForAnEarlierYear()
    {
        var now = new DateTime(2026, 1, 20, 0, 0, 0, DateTimeKind.Utc);

        Assert.Equal("Already submitted to Mercy Health by Devon Pike on 12 Jan (Ortiz ICU job)",
            SubmittalDuplicateRules.Message("Mercy Health", "Devon Pike", new DateTime(2026, 1, 12), "Ortiz ICU", false, false, now));
        Assert.Equal("Already submitted to Mercy Health by Devon Pike on 12 Dec 2025 (Ortiz ICU job)",
            SubmittalDuplicateRules.Message("Mercy Health", "Devon Pike", new DateTime(2025, 12, 12), "Ortiz ICU", false, false, now));
    }

    [Fact]
    public void Message_CopesWithMissingNames_AHiddenJob_AndAnEmailMatch()
    {
        var now = new DateTime(2026, 9, 30, 0, 0, 0, DateTimeKind.Utc);

        Assert.Equal("Already submitted to this client by a colleague on 5 Sep (a confidential job), under another record with the same email",
            SubmittalDuplicateRules.Message(null, " ", new DateTime(2026, 9, 5), "Secret", true, true, now));
        Assert.Equal("Already submitted to Mercy Health by Devon Pike on 5 Sep",
            SubmittalDuplicateRules.Message("Mercy Health", "Devon Pike", new DateTime(2026, 9, 5), null, false, false, now));
    }
}
