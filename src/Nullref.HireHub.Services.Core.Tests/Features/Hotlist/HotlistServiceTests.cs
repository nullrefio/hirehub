using Microsoft.EntityFrameworkCore.Infrastructure;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Export.Models;
using Nullref.HireHub.Services.Core.Features.Hotlist.Models;
using Nullref.HireHub.Services.Core.Features.Hotlist.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Core.Tests.Features.Email.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Hotlist;

/// <summary>
/// Chunk 59b: hotlists on the in-memory database. Covers the CRUD and the ownership rule (a private list is a 404 to everyone else, a shared one is read-only), the unique name, bulk add / remove / reorder with a gap-free order,
/// what each viewer sees inside a shared list (candidates need ViewCandidates, jobs follow the board's visibility including confidential jobs, contacts are open to staff), the audit entries, the bulk email through a template,
/// and the schema rules (the exactly-one-target check constraint, the unique indexes, Restrict foreign keys).
/// </summary>
public class HotlistServiceTests : BoardSignalsTestBase
{
    private readonly FakeEmailSender _sender = new();

    private HotlistService Service()
        => GetService<HotlistService>(GetJobAuthorizationService(), GetService<AuditService>(),
            GetService<TicketEmailService>(GetJobAuthorizationService(), GetService<AuditService>(), _sender, new EmailRenderingService()));

    private static SaveHotlistModel Save(string name = "Hot ICU RNs", SavedViewShareScopeConstants scope = SavedViewShareScopeConstants.Private, string? description = null)
        => new() { Name = name, ShareScope = scope, Description = description };

    private Guid SeedContact(string first = "Jo", string last = "Ortiz")
    {
        using var context = OpenTenantContext();
        var client = new TenantEntity.Client { Name = $"Client {Guid.NewGuid():N}" };
        context.Client.Add(client);
        var contact = new TenantEntity.ClientContact { ClientId = client.Id, FirstName = first, LastName = last, Title = "Nurse Manager", Email = "jo@client.test" };
        context.ClientContact.Add(contact);
        context.SaveChanges();
        return contact.Id;
    }

    private int Audits(Guid hotlistId, AuditActionConstants action)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Count(x => x.SubjectType == AuditSubjectTypeConstants.Hotlist && x.SubjectId == hotlistId && x.Action == action);
    }

    private List<(int Ordinal, Guid Id)> Order(Guid hotlistId)
    {
        using var context = OpenTenantContext();
        return context.HotlistItem.AsNoTracking().Where(x => x.HotlistId == hotlistId).OrderBy(x => x.Ordinal).Select(x => new { x.Ordinal, x.Id }).AsEnumerable().Select(x => (x.Ordinal, x.Id)).ToList();
    }

    private async Task<(Guid HotlistId, Guid[] Candidates)> SeedListWithCandidates(int count = 3, SavedViewShareScopeConstants scope = SavedViewShareScopeConstants.Private)
    {
        var list = await Service().Create(Save(scope: scope));
        var candidates = Enumerable.Range(0, count).Select(i => SeedCandidate($"C{i}", "Nurse")).ToArray();
        await Service().AddItems(list.Id, new AddHotlistItemsModel { CandidateIds = candidates.ToList() });
        return (list.Id, candidates);
    }

    // ---- create / update / delete

    [Fact]
    public async Task Create_MakesAListOwnedByTheCaller_AndAudits()
    {
        var admin = SignInAsAdmin();

        var created = await Service().Create(Save("  Hot ICU RNs  ", description: "  available Nov  "));

        Assert.Equal("Hot ICU RNs", created.Name);
        Assert.Equal("available Nov", created.Description);
        Assert.Equal(admin, created.OwnerUserId);
        Assert.True(created.IsOwner);
        Assert.Equal(SavedViewShareScopeConstants.Private, created.ShareScope);
        Assert.Equal(0, created.ItemCount);
        Assert.Equal(1, Audits(created.Id, AuditActionConstants.Create));
    }

    [Fact]
    public async Task Create_RefusesASecondListWithTheSameName_IgnoringCase_ButAnotherOwnerMayReuseIt()
    {
        SignInAsAdmin();
        await Service().Create(Save("Hot ICU RNs"));

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Service().Create(Save("hot icu rns")));
        Assert.Equal("hotlist_name_taken", ex.Code);

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        var other = await Service().Create(Save("Hot ICU RNs"));
        Assert.Equal("Hot ICU RNs", other.Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_NeedsAName(string name)
    {
        SignInAsAdmin();

        await Assert.ThrowsAnyAsync<Exception>(() => Service().Create(Save(name)));
    }

    [Fact]
    public async Task Update_RenamesDescribesAndReshares_ForTheOwnerOnly()
    {
        SignInAsAdmin();
        var list = await Service().Create(Save("Old"));

        var updated = await Service().Update(list.Id, Save("New", SavedViewShareScopeConstants.Tenant, "shared"));

        Assert.Equal(("New", "shared", SavedViewShareScopeConstants.Tenant), (updated.Name, updated.Description, updated.ShareScope));
        Assert.Equal(1, Audits(list.Id, AuditActionConstants.Update));

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().Update(list.Id, Save("Hijack", SavedViewShareScopeConstants.Tenant)));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().Delete(list.Id));
    }

    [Fact]
    public async Task Update_KeepingTheOwnNameIsFine_AndTakingAnotherOfMyListsIsRefused()
    {
        SignInAsAdmin();
        var first = await Service().Create(Save("One"));
        await Service().Create(Save("Two"));

        await Service().Update(first.Id, Save("One", SavedViewShareScopeConstants.Tenant));
        var ex = await Assert.ThrowsAsync<ConflictException>(() => Service().Update(first.Id, Save("two")));
        Assert.Equal("hotlist_name_taken", ex.Code);
    }

    [Fact]
    public async Task Delete_RemovesTheItemsBeforeTheList_AndLeavesTheCandidatesAlone()
    {
        SignInAsAdmin();
        var (listId, candidates) = await SeedListWithCandidates();

        await Service().Delete(listId);

        using var context = OpenTenantContext();
        Assert.Empty(context.HotlistItem);
        Assert.Empty(context.Hotlist);
        Assert.Equal(candidates.Length, context.Candidate.Count(x => candidates.Contains(x.Id)));
        Assert.Equal(1, Audits(listId, AuditActionConstants.Delete));
    }

    // ---- reading and sharing

    [Fact]
    public async Task List_ShowsMyListsAndTheOnesSharedWithTheCompany_NotSomeoneElsesPrivateOnes()
    {
        SignInAsAdmin();
        await Service().Create(Save("Admin private"));
        await Service().Create(Save("Admin shared", SavedViewShareScopeConstants.Tenant));

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        await Service().Create(Save("Mine"));

        var names = (await Service().List()).Items.Select(x => (x.Name, x.IsOwner)).ToList();

        Assert.Equal([("Admin shared", false), ("Mine", true)], names);
    }

    [Fact]
    public async Task Get_AndListItems_AreA404ForSomeoneElsesPrivateList_ButWorkForASharedOne()
    {
        SignInAsAdmin();
        var privateList = await Service().Create(Save("Private"));
        var shared = await Service().Create(Save("Shared", SavedViewShareScopeConstants.Tenant));

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().Get(privateList.Id));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().ListItems(privateList.Id, new HotlistItemListQueryModel()));
        Assert.Equal("Shared", (await Service().Get(shared.Id)).Name);
        Assert.False((await Service().Get(shared.Id)).IsOwner);
    }

    [Fact]
    public async Task ASharedListIsReadOnlyForEveryoneButItsOwner()
    {
        SignInAsAdmin();
        var (listId, candidates) = await SeedListWithCandidates(scope: SavedViewShareScopeConstants.Tenant);
        var items = Order(listId);

        SignInAsAdmin();
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().AddItems(listId, new AddHotlistItemsModel { CandidateIds = [SeedCandidate("X", "Y")] }));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().RemoveItems(listId, new RemoveHotlistItemsModel { ItemIds = [items[0].Id] }));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().MoveItems(listId, new MoveHotlistItemsModel { ItemIds = [items[1].Id], Direction = HotlistMoveDirectionConstants.Top }));
        Assert.Equal(candidates.Length, Order(listId).Count);
    }

    [Fact]
    public async Task ASharedListCannotBeRenamedReSharedOrDeletedByAColleague_EvenOneWhoMayEditCandidates()
    {
        SignInAsAdmin();
        var (listId, candidates) = await SeedListWithCandidates(scope: SavedViewShareScopeConstants.Tenant);

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates);
        // Readable, so a colleague sees it; but every write is owner-only (404, not 403: the same answer as for a list that does not exist).
        Assert.NotNull(await Service().Get(listId));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().Update(listId, Save("Hijack", SavedViewShareScopeConstants.Private)));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().Delete(listId));

        using var context = OpenTenantContext();
        Assert.Single(context.Hotlist);
        var row = context.Hotlist.Single();
        Assert.Equal(("Hot ICU RNs", SavedViewShareScopeConstants.Tenant), (row.Name, row.ShareScope));
        Assert.Equal(candidates.Length, context.HotlistItem.Count());
    }

    // ---- add

    [Fact]
    public async Task AddItems_AppendsCandidatesJobsAndContacts_InTheOrderAsked_WithGapFreeOrdinals()
    {
        var admin = SignInAsAdmin();
        var world = SeedWorld();
        var list = await Service().Create(Save());
        var candidate = SeedCandidate("Ann", "Zed");
        var contact = SeedContact();

        var result = await Service().AddItems(list.Id, new AddHotlistItemsModel { CandidateIds = [world.CandidateId, candidate], JobIds = [world.JobId], ClientContactIds = [contact] });

        Assert.Equal((4, 0), (result.SucceededCount, result.FailedCount));
        Assert.Equal([1, 2, 3, 4], Order(list.Id).Select(x => x.Ordinal));
        var page = await Service().ListItems(list.Id, new HotlistItemListQueryModel());
        Assert.Equal(4, page.TotalItems);
        Assert.Equal([HotlistItemKindConstants.Candidate, HotlistItemKindConstants.Candidate, HotlistItemKindConstants.Job, HotlistItemKindConstants.ClientContact], page.Items.Select(x => x.Kind));
        Assert.Equal(["Ada Lovelace", "Ann Zed", "Staff Nurse", "Jo Ortiz"], page.Items.Select(x => x.Name));
        Assert.All(page.Items, x => Assert.Equal(admin, x.AddedByUserId));
        Assert.Equal("Nurse Manager", page.Items[3].Detail?.Split(',')[0]);
        Assert.Equal("jo@client.test", page.Items[3].Email);
        var counts = (await Service().Get(list.Id));
        Assert.Equal((2, 1, 1, 4), (counts.CandidateCount, counts.JobCount, counts.ClientContactCount, counts.ItemCount));
        Assert.Equal(1, Audits(list.Id, AuditActionConstants.Update));
    }

    [Fact]
    public async Task AddItems_ExactlyOneTargetPerRow_AndNeverTwoOfTheSameTarget()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var list = await Service().Create(Save());

        await Service().AddItems(list.Id, new AddHotlistItemsModel { CandidateIds = [world.CandidateId, world.CandidateId], JobIds = [world.JobId] });
        var again = await Service().AddItems(list.Id, new AddHotlistItemsModel { CandidateIds = [world.CandidateId] });

        using var context = OpenTenantContext();
        var rows = context.HotlistItem.AsNoTracking().Where(x => x.HotlistId == list.Id).ToList();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, x => Assert.True(HotlistRules_HasExactlyOne(x)));
        var done = Assert.Single(again.Items);
        Assert.True(done.Succeeded);
        Assert.Equal("Already on the list.", done.Message);
        Assert.Equal(1, Audits(list.Id, AuditActionConstants.Update));
    }

    private static bool HotlistRules_HasExactlyOne(TenantEntity.HotlistItem item)
        => Nullref.HireHub.Services.Core.Features.Hotlist.Utilities.HotlistRules.HasExactlyOneTarget(item.CandidateId, item.JobId, item.ClientContactId);

    [Fact]
    public async Task AddItems_ReportsWhatCouldNotBeAdded_AndStillAddsTheRest()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var list = await Service().Create(Save());
        var missing = Guid.NewGuid();

        var result = await Service().AddItems(list.Id, new AddHotlistItemsModel { CandidateIds = [world.CandidateId, missing], JobIds = [Guid.NewGuid()], ClientContactIds = [Guid.NewGuid()] });

        Assert.Equal((1, 3), (result.SucceededCount, result.FailedCount));
        Assert.Equal("Candidate not found.", result.Items.Single(x => x.TargetId == missing).Message);
        Assert.Single(Order(list.Id));
    }

    [Fact]
    public async Task AddItems_TakesTicketIds_AsTheirCandidates_OnceEach()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var other = SeedCandidate("Bea", "Cole");
        var t1 = SeedTicket(world);
        var t2 = SeedTicket(world, candidateId: other);
        var t3 = SeedTicket(world, stageId: world.NoTargetStageId);
        var list = await Service().Create(Save());

        var result = await Service().AddItems(list.Id, new AddHotlistItemsModel { TicketIds = [t1, t2, t3, Guid.NewGuid()], CandidateIds = [other] });

        Assert.Equal(2, result.Items.Count(x => x.Succeeded));
        var gone = Assert.Single(result.Items, x => !x.Succeeded);
        Assert.Contains("ticket was not found", gone.Message);
        Assert.Equal(["Ada Lovelace", "Bea Cole"], (await Service().ListItems(list.Id, new HotlistItemListQueryModel())).Items.Select(x => x.Name).OrderBy(x => x));
        Assert.Equal(2, Order(list.Id).Count);
    }

    [Fact]
    public async Task AddItems_RefusesAnEmptyOrOversizedBatch()
    {
        SignInAsAdmin();
        var list = await Service().Create(Save());

        await Assert.ThrowsAnyAsync<Exception>(() => Service().AddItems(list.Id, new AddHotlistItemsModel()));
        await Assert.ThrowsAnyAsync<Exception>(() => Service().AddItems(list.Id, new AddHotlistItemsModel { CandidateIds = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList() }));
    }

    [Fact]
    public async Task AddItems_StopsAtTheListCap_With422HotlistFull()
    {
        SignInAsAdmin();
        var list = await Service().Create(Save());
        using (var context = OpenTenantContext())
        {
            var candidates = Enumerable.Range(0, HotlistService.MaxItemsPerList).Select(i => new TenantEntity.Candidate { FirstName = $"C{i}", LastName = "N" }).ToList();
            context.Candidate.AddRange(candidates);
            context.HotlistItem.AddRange(candidates.Select((c, i) => new TenantEntity.HotlistItem { HotlistId = list.Id, CandidateId = c.Id, AddedByUserId = Guid.NewGuid(), AddedAt = Now, Ordinal = i + 1 }));
            context.SaveChanges();
        }

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().AddItems(list.Id, new AddHotlistItemsModel { CandidateIds = [SeedCandidate("One", "More")] }));

        Assert.Equal("hotlist_full", ex.Code);
    }

    // ---- who sees what

    [Fact]
    public async Task AViewerWithoutViewCandidates_CannotAddCandidates_AndDoesNotSeeThemInASharedList()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var contact = SeedContact();
        var list = await Service().Create(Save("Shared", SavedViewShareScopeConstants.Tenant));
        await Service().AddItems(list.Id, new AddHotlistItemsModel { CandidateIds = [world.CandidateId], JobIds = [world.JobId], ClientContactIds = [contact] });

        var viewer = SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var seen = await Service().ListItems(list.Id, new HotlistItemListQueryModel());
        var header = await Service().Get(list.Id);

        Assert.Equal([HotlistItemKindConstants.Job, HotlistItemKindConstants.ClientContact], seen.Items.Select(x => x.Kind));
        Assert.Equal((0, 1, 1, 2), (header.CandidateCount, header.JobCount, header.ClientContactCount, header.ItemCount));

        var mine = await Service().Create(Save("Mine"));
        var refused = await Service().AddItems(mine.Id, new AddHotlistItemsModel { CandidateIds = [world.CandidateId] });
        Assert.False(Assert.Single(refused.Items).Succeeded);
        Assert.Contains("View Candidates", refused.Items[0].Message);
        Assert.NotEqual(Guid.Empty, viewer);
    }

    [Fact]
    public async Task AConfidentialJob_IsHiddenFromSomeoneWhoCannotSeeIt_InTheListAndInTheCounts_AndCannotBeAddedByThem()
    {
        SignInAsAdmin();
        var world = SeedWorld(confidentialJob: true);
        var openJob = SeedJob(world, title: "Open job");
        var list = await Service().Create(Save("Shared", SavedViewShareScopeConstants.Tenant));
        await Service().AddItems(list.Id, new AddHotlistItemsModel { JobIds = [world.JobId, openJob] });

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates);
        var seen = await Service().ListItems(list.Id, new HotlistItemListQueryModel());
        var header = await Service().Get(list.Id);

        Assert.Equal(["Open job"], seen.Items.Select(x => x.Name));
        Assert.Equal(1, seen.TotalItems);
        Assert.Equal(1, header.JobCount);
        var mine = await Service().Create(Save("Mine"));
        var attempt = await Service().AddItems(mine.Id, new AddHotlistItemsModel { JobIds = [world.JobId] });
        Assert.False(Assert.Single(attempt.Items).Succeeded);

        // Granted on that job (any actor role) lets them see it again.
        var viewer = userContext.UserId;
        GrantJobRole(world.JobId, viewer);
        Assert.Equal(2, (await Service().ListItems(list.Id, new HotlistItemListQueryModel())).TotalItems);
    }

    [Fact]
    public async Task AJobScopedViewer_SeesOnlyTheJobsTheyHoldAGrantOn()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var granted = SeedJob(world, title: "Granted");
        var list = await Service().Create(Save("Shared", SavedViewShareScopeConstants.Tenant));
        await Service().AddItems(list.Id, new AddHotlistItemsModel { JobIds = [world.JobId, granted] });

        var viewer = SignInAsUserWithPermissions(PermissionConstants.EditCandidates);
        GrantJobRole(granted, viewer);

        var seen = await Service().ListItems(list.Id, new HotlistItemListQueryModel());

        Assert.Equal(["Granted"], seen.Items.Select(x => x.Name));
    }

    [Fact]
    public async Task ListItems_FiltersByKind_SearchesTheName_AndPages()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var list = await Service().Create(Save());
        await Service().AddItems(list.Id, new AddHotlistItemsModel
        {
            CandidateIds = [world.CandidateId, SeedCandidate("Bea", "Cole"), SeedCandidate("Cy", "Dunn")],
            JobIds = [world.JobId],
            ClientContactIds = [SeedContact()],
        });

        Assert.Equal(3, (await Service().ListItems(list.Id, new HotlistItemListQueryModel { Kind = HotlistItemKindConstants.Candidate })).TotalItems);
        Assert.Equal(["Bea Cole"], (await Service().ListItems(list.Id, new HotlistItemListQueryModel { Search = "  COLE " })).Items.Select(x => x.Name));
        var page = await Service().ListItems(list.Id, new HotlistItemListQueryModel { PageSize = 2, PageNumber = 2 });
        Assert.Equal((5, 2, 2), (page.TotalItems, page.Items.Count, page.PageNumber));
        Assert.Equal([3, 4], page.Items.Select(x => x.Ordinal));
    }

    [Fact]
    public async Task ACandidateEntry_CarriesTheFirstOpenAvailabilityDay()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        using (var context = OpenTenantContext())
        {
            context.Candidate.Single(x => x.Id == world.CandidateId).Email = "ada@example.com";
            var party = new TenantEntity.Party { CandidateEmail = "ada@example.com" };
            context.Party.Add(party);
            context.CandidateAvailability.Add(new TenantEntity.CandidateAvailability
            {
                PartyId = party.Id,
                Windows = [new TenantEntity.AvailabilityWindow { From = new DateOnly(2026, 11, 2), To = new DateOnly(2026, 12, 20) }, new TenantEntity.AvailabilityWindow { From = new DateOnly(2026, 1, 1), To = new DateOnly(2026, 2, 1) }],
                ConfirmedAt = Now,
            });
            context.SaveChanges();
        }

        var list = await Service().Create(Save());
        await Service().AddItems(list.Id, new AddHotlistItemsModel { CandidateIds = [world.CandidateId] });

        var item = Assert.Single((await Service().ListItems(list.Id, new HotlistItemListQueryModel())).Items);
        Assert.Equal(new DateOnly(2026, 11, 2), item.AvailableFrom);
    }

    // ---- remove / reorder

    [Fact]
    public async Task RemoveItems_TakesEntriesOff_ClosesTheGap_AndReportsTheOnesNotOnTheList()
    {
        SignInAsAdmin();
        var (listId, _) = await SeedListWithCandidates(4);
        var before = Order(listId);
        var stray = Guid.NewGuid();

        var result = await Service().RemoveItems(listId, new RemoveHotlistItemsModel { ItemIds = [before[1].Id, before[2].Id, stray] });

        Assert.Equal((2, 1), (result.SucceededCount, result.FailedCount));
        Assert.Equal("Not on this hotlist.", result.Items.Single(x => x.TargetId == stray).Message);
        var after = Order(listId);
        Assert.Equal([1, 2], after.Select(x => x.Ordinal));
        Assert.Equal([before[0].Id, before[3].Id], after.Select(x => x.Id));
        Assert.Equal(2, Audits(listId, AuditActionConstants.Update));
    }

    [Fact]
    public async Task MoveItems_Top_Bottom_Up_Down_PersistAGapFreeOrder_AndAudit()
    {
        SignInAsAdmin();
        var (listId, _) = await SeedListWithCandidates(4);
        var ids = Order(listId).Select(x => x.Id).ToArray();

        await Service().MoveItems(listId, new MoveHotlistItemsModel { ItemIds = [ids[3]], Direction = HotlistMoveDirectionConstants.Top });
        Assert.Equal([ids[3], ids[0], ids[1], ids[2]], Order(listId).Select(x => x.Id));

        await Service().MoveItems(listId, new MoveHotlistItemsModel { ItemIds = [ids[3]], Direction = HotlistMoveDirectionConstants.Bottom });
        Assert.Equal([ids[0], ids[1], ids[2], ids[3]], Order(listId).Select(x => x.Id));

        await Service().MoveItems(listId, new MoveHotlistItemsModel { ItemIds = [ids[2]], Direction = HotlistMoveDirectionConstants.Up });
        Assert.Equal([ids[0], ids[2], ids[1], ids[3]], Order(listId).Select(x => x.Id));

        await Service().MoveItems(listId, new MoveHotlistItemsModel { ItemIds = [ids[0]], Direction = HotlistMoveDirectionConstants.Down });
        Assert.Equal([ids[2], ids[0], ids[1], ids[3]], Order(listId).Select(x => x.Id));
        Assert.Equal([1, 2, 3, 4], Order(listId).Select(x => x.Ordinal));
        Assert.Equal(5, Audits(listId, AuditActionConstants.Update));
    }

    [Fact]
    public async Task MoveItems_AnEntryThatIsNotOnTheList_Is404()
    {
        SignInAsAdmin();
        var (listId, _) = await SeedListWithCandidates(2);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().MoveItems(listId, new MoveHotlistItemsModel { ItemIds = [Guid.NewGuid()], Direction = HotlistMoveDirectionConstants.Top }));
    }

    // ---- email

    private async Task<Guid> SeedTemplate()
    {
        var template = await GetService<EmailTemplateService>().Create(new SaveEmailTemplateModel { Name = "Hot role", Subject = "A role for you at {{job.title}}", Body = "Hi {{candidate.first_name}}, are you free in November?" });
        return template.Id;
    }

    [Fact]
    public async Task EmailItems_SendsTheTemplateToEachCandidateFromTheirNewestApplication_AndReportsTheRest()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var withTicket = world.CandidateId;
        using (var context = OpenTenantContext())
        {
            context.Candidate.Single(x => x.Id == withTicket).Email = "ada@example.com";
            context.SaveChanges();
        }

        var noTicket = SeedCandidate("Bea", "Cole");
        var noEmail = SeedCandidate("Cy", "Dunn");
        using (var context = OpenTenantContext())
        {
            context.Candidate.Single(x => x.Id == noTicket).Email = "bea@example.com";
            context.SaveChanges();
        }

        SeedTicket(world);
        SeedTicket(world, candidateId: noEmail);
        var contact = SeedContact();
        var list = await Service().Create(Save());
        await Service().AddItems(list.Id, new AddHotlistItemsModel { CandidateIds = [withTicket, noTicket, noEmail], ClientContactIds = [contact] });
        var items = (await Service().ListItems(list.Id, new HotlistItemListQueryModel())).Items;
        var templateId = await SeedTemplate();

        var result = await Service().EmailItems(list.Id, new EmailHotlistModel { ItemIds = items.Select(x => x.Id).ToList(), EmailTemplateId = templateId });

        Assert.Equal((1, 3), (result.SucceededCount, result.FailedCount));
        var sent = Assert.Single(_sender.Sent);
        Assert.Equal(("ada@example.com", "A role for you at Staff Nurse", "Hi Ada, are you free in November?"), sent);
        Assert.Contains("No application you can see", result.Items.Single(x => x.Name == "Bea Cole").Message);
        Assert.Equal("No email address on file.", result.Items.Single(x => x.Name == "Cy Dunn").Message);
        Assert.Equal("Only candidates can be emailed from a hotlist.", result.Items.Single(x => x.Kind == HotlistItemKindConstants.ClientContact).Message);
        using var context2 = OpenTenantContext();
        Assert.Equal(1, context2.TicketEmail.Count());
    }

    [Fact]
    public async Task EmailItems_NeedsEditCandidatesOnTheApplication_AndAKnownTemplate()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        using (var context = OpenTenantContext())
        {
            context.Candidate.Single(x => x.Id == world.CandidateId).Email = "ada@example.com";
            context.SaveChanges();
        }

        SeedTicket(world);
        var list = await Service().Create(Save("Shared", SavedViewShareScopeConstants.Tenant));
        await Service().AddItems(list.Id, new AddHotlistItemsModel { CandidateIds = [world.CandidateId] });
        var itemId = Order(list.Id).Single().Id;
        var templateId = await SeedTemplate();

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);
        var refused = await Service().EmailItems(list.Id, new EmailHotlistModel { ItemIds = [itemId], EmailTemplateId = templateId });

        Assert.Equal("Not authorized to email this candidate.", Assert.Single(refused.Items).Message);
        Assert.Empty(_sender.Sent);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().EmailItems(list.Id, new EmailHotlistModel { ItemIds = [itemId], EmailTemplateId = Guid.NewGuid() }));
    }

    // ---- export

    [Fact]
    public async Task ReadForExport_ReturnsTheVisibleEntriesInOrder_ForAReadableList_And404ForAPrivateOne()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var list = await Service().Create(Save("Hot ICU RNs", SavedViewShareScopeConstants.Tenant));
        await Service().AddItems(list.Id, new AddHotlistItemsModel { CandidateIds = [world.CandidateId], JobIds = [world.JobId] });
        var privateList = await Service().Create(Save("Private"));

        var (hotlist, items) = await Service().ReadForExport(list.Id);
        Assert.Equal("Hot ICU RNs", hotlist.Name);
        Assert.Equal(["Ada Lovelace", "Staff Nurse"], items.Select(x => x.Name));

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var (_, seen) = await Service().ReadForExport(list.Id);
        Assert.Equal(["Staff Nurse"], seen.Select(x => x.Name));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().ReadForExport(privateList.Id));
    }

    // ---- schema

    [Fact]
    public void TheModel_HasTheOneTargetCheckConstraint_TheUniqueIndexesAndRestrictForeignKeys()
    {
        using var context = OpenTenantContext();
        var model = context.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model;
        var item = model.FindEntityType(typeof(TenantEntity.HotlistItem))!;

        var check = Assert.Single(item.GetCheckConstraints());
        Assert.Equal("ck_hotlist_item_exactly_one_target", check.Name);
        Assert.Equal("num_nonnulls(candidate_id, job_id, client_contact_id) = 1", check.Sql);

        var unique = item.GetIndexes().Where(x => x.IsUnique).Select(x => string.Join(",", x.Properties.Select(p => p.Name))).OrderBy(x => x).ToList();
        Assert.Equal(["HotlistId,CandidateId", "HotlistId,ClientContactId", "HotlistId,JobId"], unique);
        Assert.Contains(model.FindEntityType(typeof(TenantEntity.Hotlist))!.GetIndexes(), x => x.IsUnique && string.Join(",", x.Properties.Select(p => p.Name)) == "OwnerUserId,Name");
        Assert.All(item.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));
        Assert.Equal(4, item.GetForeignKeys().Count());
    }
}
