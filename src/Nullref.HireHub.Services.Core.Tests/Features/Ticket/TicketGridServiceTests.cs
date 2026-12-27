using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Filtering;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Ticket;

/// <summary>
/// Chunk 59a: <c>GET tickets/grid</c>. The grid keeps exactly the board's tickets for the same saved view and scope (the property the plan asks to test), sorts and pages on the server, flattens client, facility, stage, assignee, readiness and
/// the latest submittal, and never shows a candidate-level column or a confidential custom field to someone who may not see it. The clock is the board-signals one (2026-09-30 12:00 UTC).
/// </summary>
public class TicketGridServiceTests : CredentialReadinessTestBase
{
    private sealed class FixedClockGridService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService, ITicketFilterEvaluator filterEvaluator, IBoardSignalsService signals)
        : TicketGridService(serviceConfiguration, jobAuthorizationService, filterEvaluator, signals)
    {
        protected override DateTime NowUtc() => Now;
    }

    /// <summary>The board-signals service the grid calls, on the same fixed clock because the grid passes its own "now" in.</summary>
    private TicketGridService Service()
    {
        var jobs = GetJobAuthorizationService();
        var filter = new TicketFilterEvaluator();
        return GetService<FixedClockGridService>(jobs, filter, GetService<BoardSignalsService>(jobs, filter));
    }

    private Task<PaginatedResponseModel<TicketGridRowModel>> Grid(TicketGridQueryModel? query = null) => Service().List(query ?? new TicketGridQueryModel { PageSize = 50 });

    private async Task<List<Guid>> GridIds(TicketGridQueryModel? query = null) => (await Grid(query ?? new TicketGridQueryModel { PageSize = 50 })).Items.Select(x => x.TicketId).ToList();

    private async Task<List<Guid>> BoardIds(Guid? savedViewId = null, Guid? clientId = null, Guid? facilityId = null)
        => (await GetTicketService().ListBoard(savedViewId, clientId, facilityId)).Items.Select(x => x.Id).ToList();

    private static List<Guid> Sorted(IEnumerable<Guid> ids) => ids.OrderBy(x => x).ToList();

    private void Assign(Guid ticketId, Guid? userId)
    {
        using var context = OpenTenantContext();
        context.Ticket.Single(x => x.Id == ticketId).AssignedToUserId = userId;
        context.SaveChanges();
    }

    private void Block(Guid ticketId, string reason)
    {
        using var context = OpenTenantContext();
        var ticket = context.Ticket.Single(x => x.Id == ticketId);
        ticket.BlockedReason = reason;
        ticket.BlockedAt = Now.AddDays(-1);
        context.SaveChanges();
    }

    [Fact]
    public async Task SameTicketsAsTheBoard_ForNoFilter_ASavedView_AndAClientScope()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var otherJob = SeedJob(world, title: "Other");
        var (clientId, facilityId) = SeedClientWithFacility("Mercy Health", "Mercy North", world.JobId);
        SeedTicket(world, daysInStage: 3);
        SeedTicket(world, daysInStage: 1);
        SeedTicket(world, jobId: otherJob, daysInStage: 2);
        SeedTicket(world, world.HiredStageId, daysInStage: 40); // older than the company's 14-day hide window: gone from both
        var view = SeedJobView(otherJob);

        Assert.Equal(Sorted(await BoardIds()), Sorted(await GridIds()));
        Assert.Equal(Sorted(await BoardIds(savedViewId: view)), Sorted(await GridIds(new TicketGridQueryModel { SavedViewId = view, PageSize = 50 })));
        Assert.Equal(Sorted(await BoardIds(clientId: clientId)), Sorted(await GridIds(new TicketGridQueryModel { ClientId = clientId, PageSize = 50 })));
        Assert.Equal(Sorted(await BoardIds(facilityId: facilityId)), Sorted(await GridIds(new TicketGridQueryModel { FacilityId = facilityId, PageSize = 50 })));
        Assert.Equal(Sorted(await BoardIds(view, clientId)), Sorted(await GridIds(new TicketGridQueryModel { SavedViewId = view, ClientId = clientId, PageSize = 50 })));
        Assert.Equal(2, (await GridIds(new TicketGridQueryModel { ClientId = clientId, PageSize = 50 })).Count);
        Assert.Equal(3, (await GridIds()).Count);
    }

    [Fact]
    public async Task AnUnusableSavedView_IsNotFound_LikeTheBoard()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SeedTicket(world);
        var someoneElsesPrivateView = SeedJobView(world.JobId, SavedViewShareScopeConstants.Private);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => Grid(new TicketGridQueryModel { SavedViewId = someoneElsesPrivateView }));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Grid(new TicketGridQueryModel { SavedViewId = Guid.NewGuid() }));
    }

    [Fact]
    public async Task Visibility_AConfidentialJobIsLeftOutForSomeoneWhoCannotSeeIt_AndTheTotalIsHonest()
    {
        var world = SeedWorld();
        var secret = SeedJob(world, confidential: true, title: "Secret");
        var visible = SeedTicket(world);
        var hidden = SeedTicket(world, jobId: secret);

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var page = await Grid();
        Assert.Equal([visible], page.Items.Select(x => x.TicketId));
        Assert.Equal(1, page.TotalItems);

        SignInAsAdmin();
        Assert.Equal(Sorted([visible, hidden]), Sorted(await GridIds()));
        Assert.Equal(Sorted(await BoardIds()), Sorted(await GridIds()));
    }

    [Fact]
    public async Task Visibility_GridAndBoardReturnTheSameTickets_ForEveryKindOfViewer()
    {
        var world = SeedWorld();
        var openJob = SeedJob(world, title: "Open");
        var grantedJob = SeedJob(world, title: "Granted");
        var secretJob = SeedJob(world, confidential: true, title: "Secret");
        var grantedSecretJob = SeedJob(world, confidential: true, title: "Secret granted");
        foreach (var job in new[] { world.JobId, openJob, grantedJob, secretJob, grantedSecretJob })
            SeedTicket(world, jobId: job);

        var viewers = new List<Guid>
        {
            SignInAsAdmin(),
            SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard),
            SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewConfidentialJobs),
            SignInAsUserWithPermissions(),
            SignInAsUserWithPermissions(),
        };
        GrantJobRole(grantedJob, viewers[3]);
        GrantJobRole(grantedSecretJob, viewers[3]);
        GrantJobRole(openJob, viewers[4]);

        var counts = new List<int>();
        foreach (var viewer in viewers)
        {
            SignInAs(viewer);
            var grid = await Grid();
            Assert.Equal(Sorted(await BoardIds()), Sorted(grid.Items.Select(x => x.TicketId)));
            Assert.Equal(grid.Items.Count, grid.TotalItems);
            counts.Add(grid.Items.Count);
        }

        Assert.Equal(new[] { 5, 3, 5, 2, 1 }, counts);
    }

    [Fact]
    public async Task Rows_AreFlattened_WithClientFacilityStageAssigneeAndSignals()
    {
        SignInAsAdmin();
        var world = SeedWorld(jobTitle: "ICU Travel RN");
        var (clientId, facilityId) = SeedClientWithFacility("Mercy Health", "Mercy North", world.JobId);
        var ann = SeedUser("Ann");
        var ticket = SeedTicket(world, daysInStage: 7);
        Assign(ticket, ann);
        Block(ticket, "Waiting on the licence check");

        var row = Assert.Single((await Grid()).Items);

        Assert.Equal(ticket, row.TicketId);
        Assert.Equal("Ada Lovelace", row.CandidateName);
        Assert.Equal("ICU Travel RN", row.JobTitle);
        Assert.Equal(clientId, row.ClientId);
        Assert.Equal("Mercy Health", row.ClientName);
        Assert.Equal(facilityId, row.FacilityId);
        Assert.Equal("Mercy North", row.FacilityName);
        Assert.Equal(world.ActiveStageId, row.StageId);
        Assert.Equal("Phone screen", row.StageName);
        Assert.Equal(StageKindConstants.Active, row.StageKind);
        Assert.Equal(world.PipelineId, row.PipelineId);
        Assert.Equal(ann, row.AssignedToUserId);
        Assert.Equal("Ann User", row.AssignedToName);
        Assert.Equal("Waiting on the licence check", row.BlockedReason);
        Assert.NotNull(row.Signals);
        Assert.Equal(7, row.Signals!.DaysInStage);
        Assert.Equal(4, row.Signals.TargetDays);
        Assert.Equal(BoardStageTimeStateConstants.Over, row.Signals.StageTimeState);
        Assert.True(row.Signals.IsBlocked);
    }

    [Fact]
    public async Task AJobWithOnlyTheOldFreeTextFacility_ShowsThatTextAndNoClient()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == world.JobId).Facility = "St Mary's (old text)";
            context.SaveChanges();
        }
        SeedTicket(world);

        var row = Assert.Single((await Grid()).Items);
        Assert.Equal("St Mary's (old text)", row.FacilityName);
        Assert.Null(row.ClientId);
        Assert.Null(row.ClientName);
    }

    [Fact]
    public async Task Readiness_AndTheLatestSubmittal_RideOnTheRowSignals()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var type = SeedType("RN licence");
        Require(world.JobId, type);
        SetEmail(world.CandidateId, "ada@candidate.test");
        var ticket = SeedTicket(world);
        using (var context = OpenTenantContext())
        {
            context.Submittal.Add(new TenantEntity.Submittal { TicketId = ticket, SubmittedAt = Now.AddDays(-2), SubmittedByUserId = Guid.NewGuid(), Status = SubmittalStatusConstants.Sent });
            context.SaveChanges();
        }

        var signals = Assert.Single((await Grid()).Items).Signals!;

        Assert.NotNull(signals.Readiness);
        Assert.Equal(1, signals.Readiness!.Required);
        Assert.Equal(0, signals.Readiness.Satisfied);
        Assert.NotNull(signals.LatestSubmittal);
        Assert.Equal(SubmittalStatusConstants.Sent, signals.LatestSubmittal!.Status);
    }

    [Fact]
    public async Task DefaultSort_IsLongestInStageFirst_AndEverySortableColumnWorksBothWays()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var zed = SeedCandidate("Zed", "Zimmer");
        var amy = SeedCandidate("Amy", "Adams");
        var jobB = SeedJob(world, title: "Zebra job");
        var young = SeedTicket(world, daysInStage: 1, candidateId: zed);
        var old = SeedTicket(world, daysInStage: 9, candidateId: amy, jobId: jobB);
        Assign(young, SeedUser("Bob"));
        Assign(old, SeedUser("Cy"));
        Block(old, "Waiting");

        Assert.Equal([old, young], await GridIds());
        Assert.Equal([old, young], await GridIds(new TicketGridQueryModel { Order = "daysInStage:desc", PageSize = 50 }));
        Assert.Equal([young, old], await GridIds(new TicketGridQueryModel { Order = "daysInStage", PageSize = 50 }));
        Assert.Equal([young, old], await GridIds(new TicketGridQueryModel { Order = "daysInStage:asc", PageSize = 50 }));

        foreach (var (column, firstAscending) in new[] { ("candidate", old), ("job", young), ("assignee", young), ("lastActivity", young), ("stage", young), ("blocked", old) })
        {
            var asc = await GridIds(new TicketGridQueryModel { Order = column, PageSize = 50 });
            var desc = await GridIds(new TicketGridQueryModel { Order = column + ":desc", PageSize = 50 });
            Assert.Equal(2, asc.Count);
            Assert.Equal(2, desc.Count);
            if (column is "candidate" or "job" or "assignee")
            {
                Assert.Equal(firstAscending, asc[0]);
                Assert.Equal(firstAscending, desc[1]);
            }
        }
    }

    [Fact]
    public async Task AnUnknownSort_FallsBackToTheDefault_NotAnError()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var young = SeedTicket(world, daysInStage: 1);
        var old = SeedTicket(world, daysInStage: 9);

        Assert.Equal([old, young], await GridIds(new TicketGridQueryModel { Order = "password:desc", PageSize = 50 }));
    }

    [Fact]
    public async Task Paging_ReturnsTheRequestedPage_TheTotal_AndCapsThePageSize()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        for (var i = 0; i < 5; i++)
            SeedTicket(world, daysInStage: i + 1);

        var first = await Grid(new TicketGridQueryModel { PageNumber = 1, PageSize = 2 });
        var third = await Grid(new TicketGridQueryModel { PageNumber = 3, PageSize = 2 });
        var all = await Grid(new TicketGridQueryModel { PageNumber = 1, PageSize = 5000 });

        Assert.Equal(5, first.TotalItems);
        Assert.Equal(2, first.Items.Count);
        Assert.Single(third.Items);
        Assert.Equal(TicketGridService.MaxPageSize, all.PageSize);
        Assert.Equal(5, all.Items.Count);
        Assert.Empty(first.Items.Select(x => x.TicketId).Intersect(third.Items.Select(x => x.TicketId)));
    }

    [Fact]
    public async Task Filters_Assignee_Unassigned_Blocked_Search_Pipeline_AndMyTickets()
    {
        var me = SignInAsAdmin();
        var world = SeedWorld();
        var grace = SeedCandidate("Grace", "Hopper");
        var other = SeedUser("Other");
        var mine = SeedTicket(world, candidateId: grace);
        var theirs = SeedTicket(world);
        var nobody = SeedTicket(world);
        Assign(mine, me);
        Assign(theirs, other);
        Block(nobody, "Stuck");

        Assert.Equal([mine], await GridIds(new TicketGridQueryModel { AssigneeIds = [me], PageSize = 50 }));
        Assert.Equal([mine], await GridIds(new TicketGridQueryModel { Chip = TicketGridChipConstants.MyTickets, PageSize = 50 }));
        Assert.Equal([nobody], await GridIds(new TicketGridQueryModel { Unassigned = true, PageSize = 50 }));
        Assert.Equal(Sorted([mine, nobody]), Sorted(await GridIds(new TicketGridQueryModel { AssigneeIds = [me], Unassigned = true, PageSize = 50 })));
        Assert.Equal([nobody], await GridIds(new TicketGridQueryModel { BlockedOnly = true, PageSize = 50 }));
        Assert.Equal([mine], await GridIds(new TicketGridQueryModel { Search = "hopp", PageSize = 50 }));
        Assert.Equal(3, (await GridIds(new TicketGridQueryModel { PipelineId = world.PipelineId, PageSize = 50 })).Count);
        Assert.Empty(await GridIds(new TicketGridQueryModel { PipelineId = Guid.NewGuid(), PageSize = 50 }));
    }

    [Fact]
    public async Task Search_MatchesTheJobTitle_TheFacilityAndTheClient()
    {
        SignInAsAdmin();
        var world = SeedWorld(jobTitle: "ICU Travel RN");
        SeedClientWithFacility("Mercy Health", "Mercy North", world.JobId);
        var ticket = SeedTicket(world);
        var plainJob = SeedJob(world, title: "Clerk");
        SeedTicket(world, jobId: plainJob);

        Assert.Equal([ticket], await GridIds(new TicketGridQueryModel { Search = "icu travel", PageSize = 50 }));
        Assert.Equal([ticket], await GridIds(new TicketGridQueryModel { Search = "mercy north", PageSize = 50 }));
        Assert.Equal([ticket], await GridIds(new TicketGridQueryModel { Search = "MERCY HEALTH", PageSize = 50 }));
    }

    [Fact]
    public async Task SignalChips_KeepTheSameCardsTheBoardChipsKeep()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var fresh = SeedTicket(world, daysInStage: 1);
        var late = SeedTicket(world, daysInStage: 5);
        var noTarget = SeedTicket(world, world.NoTargetStageId, daysInStage: 30);

        var past = await GridIds(new TicketGridQueryModel { Chip = TicketGridChipConstants.PastTarget, PageSize = 50 });

        Assert.Equal([late], past);
        Assert.DoesNotContain(fresh, past);
        Assert.DoesNotContain(noTarget, past);
        Assert.Equal(1, (await Grid(new TicketGridQueryModel { Chip = TicketGridChipConstants.PastTarget, PageSize = 50 })).TotalItems);
        Assert.Empty(await GridIds(new TicketGridQueryModel { Chip = TicketGridChipConstants.FeedbackDue, PageSize = 50 }));
        Assert.Empty(await GridIds(new TicketGridQueryModel { Chip = TicketGridChipConstants.WaitingOnMe, PageSize = 50 }));
    }

    [Fact]
    public async Task ColourRule_IsFilledOnlyInRulesMode()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        var view = SeedJobView(world.JobId);
        var rule = SeedColorRule(view, "amber", 0);

        var plain = Assert.Single((await Grid()).Items);
        var withRules = Assert.Single((await Grid(new TicketGridQueryModel { ColorMode = BoardCardColorModeConstants.Rules, PageSize = 50 })).Items);

        Assert.Null(plain.Signals!.ColorRuleId);
        Assert.Equal(ticket, withRules.TicketId);
        Assert.Equal(rule, withRules.Signals!.ColorRuleId);
    }

    [Fact]
    public async Task CustomFieldValues_AreReturned_ButAConfidentialFieldIsStrippedWithoutPermission()
    {
        var world = SeedWorld();
        Guid plain, secret;
        using (var context = OpenTenantContext())
        {
            var a = new TenantEntity.CustomField { Name = "Shift pref", Type = CustomFieldTypeConstants.Text };
            var b = new TenantEntity.CustomField { Name = "Salary ask", Type = CustomFieldTypeConstants.Text, IsConfidential = true };
            context.CustomField.AddRange(a, b);
            context.SaveChanges();
            plain = a.Id;
            secret = b.Id;
        }
        var ticket = SeedTicket(world);
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == ticket).CustomFieldValues = new Dictionary<Guid, string?> { [plain] = "Nights", [secret] = "150k" };
            context.SaveChanges();
        }

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var limited = Assert.Single((await Grid()).Items);
        Assert.Equal("Nights", limited.CustomFieldValues[plain]);
        Assert.False(limited.CustomFieldValues.ContainsKey(secret));

        SignInAsAdmin();
        var full = Assert.Single((await Grid()).Items);
        Assert.Equal("150k", full.CustomFieldValues[secret]);
    }

    [Fact]
    public async Task LicenceStates_ShowAPtCompactPrivilegeForItsOwnStateOnly_AndAGenericStateLicenceStaysSingle()
    {
        var world = SeedWorld();
        var privilege = SeedType("PT Compact privilege");
        var generic = SeedType("State licence (RN, LPN, APRN, MD, DO, PA, PT, OT, SLP)");
        using (var context = OpenTenantContext())
        {
            foreach (var id in new[] { privilege, generic })
                context.CredentialType.Single(x => x.Id == id).Category = CredentialCategoryConstants.License;
            context.SaveChanges();
        }
        SetEmail(world.CandidateId, "ada@candidate.test");
        var first = Give("ada@candidate.test", privilege, CandidateCredentialStatusConstants.Verified, DateOnly.FromDateTime(Now).AddDays(200));
        var second = Give("ada@candidate.test", generic, CandidateCredentialStatusConstants.Verified, DateOnly.FromDateTime(Now).AddDays(200));
        using (var context = OpenTenantContext())
        {
            context.CandidateCredential.Single(x => x.Id == first).IssuingState = "OR";
            context.CandidateCredential.Single(x => x.Id == second).IssuingState = "WA";
            context.SaveChanges();
        }
        SeedTicket(world);

        SignInAsAdmin();
        var row = Assert.Single((await Grid()).Items);

        Assert.Equal(["OR", "WA"], row.LicenceStates.OrderBy(x => x));
    }

    [Fact]
    public async Task LicenceStatesAndAvailability_NeedViewCandidates_AndAreEmptyWithoutIt()
    {
        var world = SeedWorld();
        var state = SeedType("State licence (RN)");
        using (var context = OpenTenantContext())
        {
            context.CredentialType.Single(x => x.Id == state).Category = CredentialCategoryConstants.License;
            context.SaveChanges();
        }
        SetEmail(world.CandidateId, "ada@candidate.test");
        var credential = Give("ada@candidate.test", state, CandidateCredentialStatusConstants.Verified, DateOnly.FromDateTime(Now).AddDays(200));
        using (var context = OpenTenantContext())
        {
            context.CandidateCredential.Single(x => x.Id == credential).IssuingState = "TX";
            var party = context.Party.Single(x => x.CandidateEmail == "ada@candidate.test");
            context.CandidateAvailability.Add(new TenantEntity.CandidateAvailability
            {
                PartyId = party.Id,
                ConfirmedAt = Now.AddDays(-1),
                Windows =
                [
                    new TenantEntity.AvailabilityWindow { From = DateOnly.FromDateTime(Now).AddDays(-100), To = DateOnly.FromDateTime(Now).AddDays(-50) },
                    new TenantEntity.AvailabilityWindow { From = DateOnly.FromDateTime(Now).AddDays(30), To = DateOnly.FromDateTime(Now).AddDays(120) },
                ],
            });
            context.SaveChanges();
        }
        SeedTicket(world);

        SignInAsAdmin();
        var full = Assert.Single((await Grid()).Items);
        Assert.Equal(["TX"], full.LicenceStates);
        Assert.Equal(DateOnly.FromDateTime(Now).AddDays(30), full.AvailableFrom);

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var limited = Assert.Single((await Grid()).Items);
        Assert.Empty(limited.LicenceStates);
        Assert.Null(limited.AvailableFrom);
    }

    [Fact]
    public async Task AvailabilityThatIsUnderWay_StartsToday()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SetEmail(world.CandidateId, "ada@candidate.test");
        using (var context = OpenTenantContext())
        {
            var party = new TenantEntity.Party { CandidateEmail = "ada@candidate.test" };
            context.Party.Add(party);
            context.SaveChanges();
            context.CandidateAvailability.Add(new TenantEntity.CandidateAvailability
            {
                PartyId = party.Id, ConfirmedAt = Now,
                Windows = [new TenantEntity.AvailabilityWindow { From = DateOnly.FromDateTime(Now).AddDays(-10), To = DateOnly.FromDateTime(Now).AddDays(10) }],
            });
            context.SaveChanges();
        }
        SeedTicket(world);

        Assert.Equal(DateOnly.FromDateTime(Now), Assert.Single((await Grid()).Items).AvailableFrom);
    }

    [Fact]
    public async Task AnEmptyBoard_IsAnEmptyPage()
    {
        SignInAsAdmin();

        var page = await Grid();

        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalItems);
        Assert.Equal(1, page.PageNumber);
    }

    [Fact]
    public async Task ARowNeverCarriesARate_TheModelHasNoRateField()
    {
        var names = typeof(TicketGridRowModel).GetProperties().Select(x => x.Name).ToList();

        Assert.DoesNotContain(names, x => x.Contains("Rate", StringComparison.OrdinalIgnoreCase) || x.Contains("Bill", StringComparison.OrdinalIgnoreCase) || x.Contains("Pay", StringComparison.OrdinalIgnoreCase));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task DueFirst_LateTicketsLead_ATicketWithNoClockIsLast_AndPagesDoNotOverlap()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var onTrack = SeedTicket(world, daysInStage: 1);                          // due in 3 days
        var late = SeedTicket(world, daysInStage: 6);                             // 2 days late
        var soon = SeedTicket(world, daysInStage: 3.5);                           // due in 12 hours
        var noTarget = SeedTicket(world, world.NoTargetStageId, daysInStage: 20);
        var onHold = SeedTicket(world, world.OnHoldStageId, daysInStage: 20);
        var withoutClock = new[] { noTarget, onHold }.OrderBy(x => x).ToList();

        Assert.Equal([late, soon, onTrack, .. withoutClock], await GridIds(new TicketGridQueryModel { Order = "due", PageSize = 50 }));
        Assert.Equal([onTrack, soon, late, .. withoutClock], await GridIds(new TicketGridQueryModel { Order = "due:desc", PageSize = 50 }));

        var first = (await Grid(new TicketGridQueryModel { Order = "due", PageSize = 2, PageNumber = 1 })).Items.Select(x => x.TicketId).ToList();
        var second = (await Grid(new TicketGridQueryModel { Order = "due", PageSize = 2, PageNumber = 2 })).Items.Select(x => x.TicketId).ToList();
        var third = (await Grid(new TicketGridQueryModel { Order = "due", PageSize = 2, PageNumber = 3 })).Items.Select(x => x.TicketId).ToList();
        Assert.Equal([late, soon], first);
        Assert.Equal([onTrack, withoutClock[0]], second);
        Assert.Equal([withoutClock[1]], third);
    }

    [Fact]
    public async Task DueFirst_RowsCarryTheirClock_AndTheTotalIsUnchanged()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var late = SeedTicket(world, daysInStage: 6);
        SeedTicket(world, world.NoTargetStageId, daysInStage: 1);

        var page = await Grid(new TicketGridQueryModel { Order = "due", PageSize = 50 });

        Assert.Equal(2, page.TotalItems);
        var row = page.Items[0];
        Assert.Equal(late, row.TicketId);
        Assert.Equal(BoardDueStateConstants.Late, row.Signals!.DueState);
        Assert.Equal(Now.AddDays(-2), row.Signals.DueAt!.Value, TimeSpan.FromSeconds(1));
        Assert.Null(page.Items[1].Signals!.DueAt);
    }
}
