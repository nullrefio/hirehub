using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Client.Models;
using Nullref.HireHub.Services.Core.Features.Client.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Client;

/// <summary>
/// Chunk 57a: clients, facilities and business contacts. Names are compared case-insensitively in the query (the in-memory database is case-sensitive, so these tests prove the service does
/// not rely on the Postgres collation). Open-job and placement counts follow the caller's job visibility.
/// </summary>
public class ClientServiceTests : BoardSignalsTestBase
{
    private ClientService Service() => GetService<ClientService>(GetJobAuthorizationService(), GetService<AuditService>());

    private static SaveClientModel NewClient(string name = "Mercy Health", ClientKindConstants kind = ClientKindConstants.HealthSystem)
        => new() { Name = name, Kind = kind, Website = "https://mercy.example", Phone = "555-0100", Notes = "Big account" };

    private static SaveFacilityModel NewFacility(string name = "Mercy General", string? state = "tx")
        => new() { Name = name, AddressLine1 = "1 Main St", City = "Austin", State = state, PostalCode = "78701", Phone = "555-0110" };

    private static SaveClientContactModel NewContact(string first = "Ana", string last = "Ortiz", Guid? facilityId = null, bool primary = false, ClientContactRoleConstants role = ClientContactRoleConstants.NurseManager)
        => new() { FirstName = first, LastName = last, Title = "Nurse Manager", Role = role, Email = $"{first}.{last}@mercy.example".ToLowerInvariant(), Phone = "555-0120", FacilityId = facilityId, IsPrimary = primary };

    private int AuditCount(AuditSubjectTypeConstants subject, Guid id, AuditActionConstants action)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Count(x => x.SubjectType == subject && x.SubjectId == id && x.Action == action);
    }

    // ---- clients

    [Fact]
    public async Task Create_SavesTheClient_TrimsTheName_AndAudits()
    {
        SignInAsAdmin();

        var created = await Service().Create(NewClient("  Mercy Health  "));

        Assert.Equal("Mercy Health", created.Name);
        Assert.Equal(ClientKindConstants.HealthSystem, created.Kind);
        Assert.True(created.IsActive);
        Assert.Equal(0, created.FacilityCount);
        Assert.Equal(1, AuditCount(AuditSubjectTypeConstants.Client, created.Id, AuditActionConstants.Create));

        var read = await Service().Get(created.Id);
        Assert.Equal("https://mercy.example", read.Website);
    }

    [Fact]
    public async Task Create_ASecondClientWithTheSameNameInAnyCase_Is409()
    {
        SignInAsAdmin();
        await Service().Create(NewClient("Mercy Health"));

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Service().Create(NewClient("MERCY health")));

        Assert.Equal("client_name_taken", ex.Code);
    }

    [Fact]
    public async Task Create_ABlankName_IsRefused()
    {
        SignInAsAdmin();

        await Assert.ThrowsAnyAsync<Exception>(() => Service().Create(NewClient("   ")));

        using var context = OpenTenantContext();
        Assert.Empty(context.Client);
    }

    [Fact]
    public async Task Update_ChangesTheFields_AndRenamingToAnotherClientsNameIs409()
    {
        SignInAsAdmin();
        var a = await Service().Create(NewClient("Alpha"));
        await Service().Create(NewClient("Beta"));

        var model = NewClient("Alpha Health", ClientKindConstants.Msp);
        var updated = await Service().Update(a.Id, model);

        Assert.Equal("Alpha Health", updated.Name);
        Assert.Equal(ClientKindConstants.Msp, updated.Kind);
        Assert.Equal(1, AuditCount(AuditSubjectTypeConstants.Client, a.Id, AuditActionConstants.Update));
        await Assert.ThrowsAsync<ConflictException>(() => Service().Update(a.Id, NewClient("beta")));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().Update(Guid.NewGuid(), NewClient("Gamma")));
    }

    [Fact]
    public async Task List_IsPagedByName_Searches_AndHidesRetiredClientsUnlessAsked()
    {
        SignInAsAdmin();
        await Service().Create(NewClient("Charlie Clinic", ClientKindConstants.Clinic));
        await Service().Create(NewClient("Alpha Health"));
        var retired = await Service().Create(NewClient("Bravo Hospital", ClientKindConstants.Hospital));
        var retire = NewClient("Bravo Hospital", ClientKindConstants.Hospital);
        retire.IsActive = false;
        await Service().Update(retired.Id, retire);

        var all = await Service().List(new ClientListQueryModel { PageNumber = 1, PageSize = 10 });
        Assert.Equal(new[] { "Alpha Health", "Charlie Clinic" }, all.Items.Select(x => x.Name).ToArray());
        Assert.Equal(2, all.TotalItems);

        var withRetired = await Service().List(new ClientListQueryModel { PageNumber = 1, PageSize = 10, IncludeInactive = true });
        Assert.Equal(new[] { "Alpha Health", "Bravo Hospital", "Charlie Clinic" }, withRetired.Items.Select(x => x.Name).ToArray());

        var search = await Service().List(new ClientListQueryModel { PageNumber = 1, PageSize = 10, Search = "CLINIC" });
        Assert.Equal("Charlie Clinic", Assert.Single(search.Items).Name);

        var page2 = await Service().List(new ClientListQueryModel { PageNumber = 2, PageSize = 1 });
        Assert.Equal("Charlie Clinic", Assert.Single(page2.Items).Name);
        Assert.Equal(2, page2.TotalItems);
    }

    [Fact]
    public async Task Get_UnknownClient_Is404()
    {
        SignInAsAdmin();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().Get(Guid.NewGuid()));
    }

    // ---- facilities

    [Fact]
    public async Task CreateFacility_UpperCasesTheState_AndAudits()
    {
        SignInAsAdmin();
        var client = await Service().Create(NewClient());

        var facility = await Service().CreateFacility(client.Id, NewFacility("Mercy General", "tx"));

        Assert.Equal("TX", facility.State);
        Assert.Equal(client.Id, facility.ClientId);
        Assert.Equal("Mercy Health", facility.ClientName);
        Assert.Equal(1, AuditCount(AuditSubjectTypeConstants.Facility, facility.Id, AuditActionConstants.Create));
        Assert.Equal(1, (await Service().Get(client.Id)).FacilityCount);
    }

    [Fact]
    public async Task CreateFacility_TheNameIsUniqueWithinAClient_ButNotAcrossClients()
    {
        SignInAsAdmin();
        var a = await Service().Create(NewClient("Alpha"));
        var b = await Service().Create(NewClient("Beta"));
        await Service().CreateFacility(a.Id, NewFacility("Main Campus"));

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Service().CreateFacility(a.Id, NewFacility("main campus")));
        var other = await Service().CreateFacility(b.Id, NewFacility("Main Campus"));

        Assert.Equal("facility_name_taken", ex.Code);
        Assert.Equal(b.Id, other.ClientId);
    }

    [Fact]
    public async Task CreateFacility_AnUnknownClient_Is404_AndABadState_IsRefused()
    {
        SignInAsAdmin();
        var client = await Service().Create(NewClient());

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().CreateFacility(Guid.NewGuid(), NewFacility()));
        await Assert.ThrowsAnyAsync<Exception>(() => Service().CreateFacility(client.Id, NewFacility("Somewhere", "Texas")));
    }

    [Fact]
    public async Task UpdateFacility_EditsIt_AndAFacilityOfAnotherClientIs404()
    {
        SignInAsAdmin();
        var a = await Service().Create(NewClient("Alpha"));
        var b = await Service().Create(NewClient("Beta"));
        var facility = await Service().CreateFacility(a.Id, NewFacility("Main Campus"));

        var edit = NewFacility("Main Campus East", "OR");
        edit.IsActive = false;
        var updated = await Service().UpdateFacility(a.Id, facility.Id, edit);

        Assert.Equal("Main Campus East", updated.Name);
        Assert.False(updated.IsActive);
        Assert.Equal(1, AuditCount(AuditSubjectTypeConstants.Facility, facility.Id, AuditActionConstants.Update));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().UpdateFacility(b.Id, facility.Id, edit));
    }

    [Fact]
    public async Task ListFacilities_GroupsByClient_AndHidesRetiredFacilitiesAndRetiredClients()
    {
        SignInAsAdmin();
        var beta = await Service().Create(NewClient("Beta"));
        var alpha = await Service().Create(NewClient("Alpha"));
        var gone = await Service().Create(NewClient("Gone Health"));
        await Service().CreateFacility(beta.Id, NewFacility("Beta Two"));
        await Service().CreateFacility(beta.Id, NewFacility("Beta One"));
        await Service().CreateFacility(alpha.Id, NewFacility("Alpha One"));
        await Service().CreateFacility(gone.Id, NewFacility("Gone One"));
        var retiredFacility = await Service().CreateFacility(alpha.Id, NewFacility("Alpha Closed"));
        var retire = NewFacility("Alpha Closed");
        retire.IsActive = false;
        await Service().UpdateFacility(alpha.Id, retiredFacility.Id, retire);
        var retireClient = NewClient("Gone Health");
        retireClient.IsActive = false;
        await Service().Update(gone.Id, retireClient);

        var picker = (await Service().ListFacilities(null, false)).Items;
        Assert.Equal(new[] { "Alpha One", "Beta One", "Beta Two" }, picker.Select(x => x.Name).ToArray());
        Assert.Equal(new[] { "Alpha", "Beta", "Beta" }, picker.Select(x => x.ClientName).ToArray());

        var everything = (await Service().ListFacilities(null, true)).Items;
        Assert.Equal(5, everything.Count);
        Assert.False(everything.Single(x => x.Name == "Gone One").ClientIsActive);

        var oneClient = (await Service().ListFacilities(beta.Id, false)).Items;
        Assert.Equal(new[] { "Beta One", "Beta Two" }, oneClient.Select(x => x.Name).ToArray());
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().ListFacilities(Guid.NewGuid(), false));
    }

    // ---- contacts

    [Fact]
    public async Task CreateContact_SavesABusinessContact_AndNeverTouchesCandidates()
    {
        SignInAsAdmin();
        var client = await Service().Create(NewClient());
        var facility = await Service().CreateFacility(client.Id, NewFacility());

        var contact = await Service().CreateContact(client.Id, NewContact(facilityId: facility.Id, primary: true));

        Assert.Equal("Ana", contact.FirstName);
        Assert.Equal(facility.Id, contact.FacilityId);
        Assert.Equal("Mercy General", contact.FacilityName);
        Assert.True(contact.IsPrimary);
        Assert.Equal(1, AuditCount(AuditSubjectTypeConstants.ClientContact, contact.Id, AuditActionConstants.Create));
        using var context = OpenTenantContext();
        Assert.Empty(context.Candidate);
    }

    [Fact]
    public async Task CreateContact_AFacilityOfAnotherClient_Is422()
    {
        SignInAsAdmin();
        var a = await Service().Create(NewClient("Alpha"));
        var b = await Service().Create(NewClient("Beta"));
        var facilityOfB = await Service().CreateFacility(b.Id, NewFacility());

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().CreateContact(a.Id, NewContact(facilityId: facilityOfB.Id)));

        Assert.Equal("facility_not_in_client", ex.Code);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().CreateContact(Guid.NewGuid(), NewContact()));
    }

    [Fact]
    public async Task SavingAPrimaryContact_DemotesTheOtherPrimaryOfTheSameScopeOnly()
    {
        SignInAsAdmin();
        var client = await Service().Create(NewClient());
        var facility = await Service().CreateFacility(client.Id, NewFacility());
        var clientWide1 = await Service().CreateContact(client.Id, NewContact("Cara", "One", primary: true));
        var facilityPrimary = await Service().CreateContact(client.Id, NewContact("Fay", "Floor", facility.Id, primary: true));

        var clientWide2 = await Service().CreateContact(client.Id, NewContact("Dev", "Two", primary: true));

        var contacts = (await Service().ListContacts(client.Id, false)).Items;
        Assert.True(contacts.Single(x => x.Id == clientWide2.Id).IsPrimary);
        Assert.False(contacts.Single(x => x.Id == clientWide1.Id).IsPrimary);
        Assert.True(contacts.Single(x => x.Id == facilityPrimary.Id).IsPrimary);
    }

    [Fact]
    public async Task ListContacts_PutsThePrimaryFirst_AndHidesRetiredContactsUnlessAsked()
    {
        SignInAsAdmin();
        var client = await Service().Create(NewClient());
        await Service().CreateContact(client.Id, NewContact("Zed", "Zimmer"));
        await Service().CreateContact(client.Id, NewContact("Amy", "Adams"));
        await Service().CreateContact(client.Id, NewContact("Pat", "Prime", primary: true));
        var leaver = await Service().CreateContact(client.Id, NewContact("Lee", "Gone"));
        var retire = NewContact("Lee", "Gone");
        retire.IsActive = false;
        await Service().UpdateContact(client.Id, leaver.Id, retire);

        var active = (await Service().ListContacts(client.Id, false)).Items;
        Assert.Equal(new[] { "Prime", "Adams", "Zimmer" }, active.Select(x => x.LastName).ToArray());
        Assert.Equal(4, (await Service().ListContacts(client.Id, true)).Items.Count);
        Assert.Equal(1, AuditCount(AuditSubjectTypeConstants.ClientContact, leaver.Id, AuditActionConstants.Update));
    }

    [Fact]
    public async Task UpdateContact_StampsRetiredAtOnRetirement_KeepsItWhileRetired_AndClearsItOnReactivation()
    {
        SignInAsAdmin();
        var client = await Service().Create(NewClient());
        var contact = await Service().CreateContact(client.Id, NewContact());

        DateTime? RetiredAt()
        {
            using var context = OpenTenantContext();
            return context.ClientContact.Single(x => x.Id == contact.Id).RetiredAt;
        }

        Assert.Null(RetiredAt());

        var retire = NewContact();
        retire.IsActive = false;
        await Service().UpdateContact(client.Id, contact.Id, retire);
        var stamped = RetiredAt();
        Assert.NotNull(stamped);

        // Editing a retired contact (still retired) does not move the retention clock.
        retire.Notes = "left in March";
        await Service().UpdateContact(client.Id, contact.Id, retire);
        Assert.Equal(stamped, RetiredAt());

        var reactivate = NewContact();
        await Service().UpdateContact(client.Id, contact.Id, reactivate);
        Assert.Null(RetiredAt());
    }

    [Fact]
    public async Task UpdateContact_ABadEmail_IsRefused_AndAContactOfAnotherClientIs404()
    {
        SignInAsAdmin();
        var a = await Service().Create(NewClient("Alpha"));
        var b = await Service().Create(NewClient("Beta"));
        var contact = await Service().CreateContact(a.Id, NewContact());

        var bad = NewContact();
        bad.Email = "not-an-email";
        await Assert.ThrowsAnyAsync<Exception>(() => Service().UpdateContact(a.Id, contact.Id, bad));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().UpdateContact(b.Id, contact.Id, NewContact()));
    }

    // ---- counts

    [Fact]
    public async Task Counts_CoverActiveFacilities_OpenJobsAtThem_AndRunningPlacements()
    {
        SignInAsAdmin();
        var (clientId, facilityId) = SeedClientWithFacility();
        var world = SeedWorld();
        var openJob = SeedJob(world, title: "Open at Mercy");
        var closedJob = SeedJob(world, title: "Closed at Mercy");
        var elsewhere = SeedJob(world, title: "Elsewhere");
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == openJob).FacilityId = facilityId;
            var closed = context.Job.Single(x => x.Id == closedJob);
            closed.FacilityId = facilityId;
            closed.IsOpen = false;
            context.SaveChanges();
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var running = SeedTicket(world, world.HiredStageId, jobId: openJob, candidateId: SeedCandidate("Run", "Ning"));
        var future = SeedTicket(world, world.HiredStageId, jobId: openJob, candidateId: SeedCandidate("Fu", "Ture"));
        var endedEarly = SeedTicket(world, world.HiredStageId, jobId: openJob, candidateId: SeedCandidate("End", "Early"));
        var runningAssignment = SeedAssignment(running, today.AddDays(-7), today.AddDays(30));
        var futureAssignment = SeedAssignment(future, today.AddDays(10), today.AddDays(100));
        var endedAssignment = SeedAssignment(endedEarly, today.AddDays(-30), today.AddDays(-2), AssignmentStatusConstants.EndedEarly);
        using (var context = OpenTenantContext())
        {
            foreach (var id in new[] { runningAssignment, futureAssignment, endedAssignment })
                context.Assignment.Single(x => x.Id == id).FacilityId = facilityId;
            context.SaveChanges();
        }

        var model = await Service().Get(clientId);

        Assert.Equal(1, model.FacilityCount);
        Assert.Equal(1, model.OpenJobCount);
        Assert.Equal(1, model.ActivePlacementCount);
    }

    [Fact]
    public async Task Counts_NeverIncludeAConfidentialJobTheCallerCannotSee()
    {
        var (clientId, facilityId) = SeedClientWithFacility();
        var world = SeedWorld();
        var plain = SeedJob(world, title: "Plain");
        var secret = SeedJob(world, confidential: true, title: "Secret");
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == plain).FacilityId = facilityId;
            context.Job.Single(x => x.Id == secret).FacilityId = facilityId;
            context.SaveChanges();
        }

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        var restricted = await Service().Get(clientId);
        SignInAsAdmin();
        var admin = await Service().Get(clientId);

        Assert.Equal(1, restricted.OpenJobCount);
        Assert.Equal(2, admin.OpenJobCount);
    }

    [Fact]
    public async Task ReadingClients_NeedsNoPermissionInTheService()
    {
        // The controller decides who may write (ManageClients) and lets any signed-in staff user read; the service itself holds no permission check.
        SignInAsUserWithPermissions();
        SeedClientWithFacility();

        var list = await Service().List(new ClientListQueryModel { PageNumber = 1, PageSize = 10 });

        Assert.Single(list.Items);
    }
}
