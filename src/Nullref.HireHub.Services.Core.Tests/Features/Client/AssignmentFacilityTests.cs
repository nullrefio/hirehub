using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Client;

/// <summary>Chunk 57a: an assignment points at a facility record. The hire effect copies the job's; a hand-recorded one picks its own; an edit is a full replace of both the record and the text.</summary>
public class AssignmentFacilityTests : BoardSignalsTestBase
{
    private static readonly DateOnly Start = new(2026, 10, 6);
    private static readonly DateOnly End = new(2027, 1, 4);

    private AssignmentService Service() => GetService<AssignmentService>(GetJobAuthorizationService(), GetService<AuditService>());

    private (Guid ClientId, Guid FacilityId) SeedFacility(string client, string facility)
    {
        using var context = OpenTenantContext();
        var c = new TenantEntity.Client { Name = client };
        var f = new TenantEntity.Facility { ClientId = c.Id, Name = facility };
        context.Client.Add(c);
        context.Facility.Add(f);
        context.SaveChanges();
        return (c.Id, f.Id);
    }

    private (World World, Guid TicketId, Guid FacilityId, Guid ClientId) HiredTicketAtFacility()
    {
        var world = SeedWorld();
        var (clientId, facilityId) = SeedFacility("Mercy Health", "Mercy General");
        using (var context = OpenTenantContext())
        {
            var job = context.Job.Single(x => x.Id == world.JobId);
            job.StartDate = new DateTime(2026, 10, 6);
            job.DurationWeeks = 13;
            job.Facility = "Mercy General";
            job.FacilityId = facilityId;
            context.SaveChanges();
        }

        return (world, SeedTicket(world, stageId: world.HiredStageId), facilityId, clientId);
    }

    [Fact]
    public async Task CreateFromHire_CopiesTheJobsFacilityRecord_AndTheClientIsOnTheModel()
    {
        SignInAsAdmin();
        var (_, ticketId, facilityId, clientId) = HiredTicketAtFacility();

        await Service().CreateFromHire(ticketId);

        var assignment = (await Service().GetForTicket(ticketId)).Assignment!;
        Assert.Equal(facilityId, assignment.FacilityId);
        Assert.Equal("Mercy General", assignment.Facility);
        Assert.Equal(clientId, assignment.ClientId);
        Assert.Equal("Mercy Health", assignment.ClientName);
    }

    [Fact]
    public async Task TheSuggestion_CarriesTheJobsFacilityId()
    {
        SignInAsAdmin();
        var (world, _, facilityId, _) = HiredTicketAtFacility();
        var other = SeedTicket(world, stageId: world.HiredStageId, candidateId: SeedCandidate("Sam", "Sung"));

        var suggestion = (await Service().GetForTicket(other)).Suggestion!;

        Assert.Equal(facilityId, suggestion.FacilityId);
        Assert.Equal("Mercy General", suggestion.Facility);
    }

    [Fact]
    public async Task Create_ByHand_WithAFacilityId_WritesTheNameOverTheText()
    {
        SignInAsAdmin();
        var (_, ticketId, _, _) = HiredTicketAtFacility();
        var (clientId, other) = SeedFacility("Baptist Health", "Baptist East");

        var created = await Service().Create(ticketId, new CreateAssignmentModel { Facility = "typed", FacilityId = other, StartDate = Start, EndDate = End });

        Assert.Equal("Baptist East", created.Facility);
        Assert.Equal(other, created.FacilityId);
        Assert.Equal(clientId, created.ClientId);
    }

    [Fact]
    public async Task Create_ByHand_WithOnlyAString_StillWorks()
    {
        SignInAsAdmin();
        var (_, ticketId, _, _) = HiredTicketAtFacility();

        var created = await Service().Create(ticketId, new CreateAssignmentModel { Facility = "Somewhere Else", StartDate = Start, EndDate = End });

        Assert.Equal("Somewhere Else", created.Facility);
        Assert.Null(created.FacilityId);
        Assert.Null(created.ClientName);
    }

    [Fact]
    public async Task Create_AnUnknownFacility_Is422_AndWritesNothing()
    {
        SignInAsAdmin();
        var (_, ticketId, _, _) = HiredTicketAtFacility();

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Create(ticketId, new CreateAssignmentModel { FacilityId = Guid.NewGuid(), StartDate = Start, EndDate = End }));

        Assert.Equal("facility_not_found", ex.Code);
        using var context = OpenTenantContext();
        Assert.Empty(context.Assignment);
    }

    [Fact]
    public async Task Update_IsAFullReplace_OfTheFacilityRecordAndTheText()
    {
        SignInAsAdmin();
        var (_, ticketId, facilityId, _) = HiredTicketAtFacility();
        await Service().CreateFromHire(ticketId);
        var (_, other) = SeedFacility("Baptist Health", "Baptist East");

        var moved = await Service().Update(ticketId, new UpdateAssignmentModel { FacilityId = other, StartDate = Start });
        Assert.Equal(other, moved.FacilityId);
        Assert.Equal("Baptist East", moved.Facility);

        // An edit that sends only the text (a caller from before facilities) drops the record and keeps the text.
        var textOnly = await Service().Update(ticketId, new UpdateAssignmentModel { Facility = "Float Pool", StartDate = Start });
        Assert.Null(textOnly.FacilityId);
        Assert.Equal("Float Pool", textOnly.Facility);

        var back = await Service().Update(ticketId, new UpdateAssignmentModel { FacilityId = facilityId, StartDate = Start });
        Assert.Equal("Mercy General", back.Facility);
    }
}
