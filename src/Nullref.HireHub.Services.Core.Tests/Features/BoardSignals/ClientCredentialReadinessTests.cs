using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

/// <summary>
/// Chunk 57c -- a client's and a facility's credential requirements join the job's own in the readiness of every ticket at that facility (board pill, drawer checklist). The narrowest source wins when a type is
/// asked for twice: the job, then the facility, then the client. Jobs without a facility, or at another client's facility, are unchanged.
/// </summary>
public class ClientCredentialReadinessTests : CredentialReadinessTestBase
{
    private CredentialReadinessService BuildReadiness() => GetService<CredentialReadinessService>(GetJobAuthorizationService());

    /// <summary>Adds a client-wide (<paramref name="facilityId"/> null) or facility-scoped requirement.</summary>
    private void RequireFromClient(Guid clientId, Guid typeId, Guid? facilityId = null, bool isRequired = true)
    {
        using var context = OpenTenantContext();
        context.ClientCredentialRequirement.Add(new TenantEntity.ClientCredentialRequirement { ClientId = clientId, FacilityId = facilityId, CredentialTypeId = typeId, IsRequired = isRequired });
        context.SaveChanges();
    }

    /// <summary>A second facility of an existing client.</summary>
    private Guid SeedFacility(Guid clientId, string name, params Guid[] jobIds)
    {
        using var context = OpenTenantContext();
        var facility = new TenantEntity.Facility { ClientId = clientId, Name = name };
        context.Facility.Add(facility);
        foreach (var job in context.Job.Where(x => jobIds.Contains(x.Id)))
        {
            job.FacilityId = facility.Id;
            job.Facility = name;
        }

        context.SaveChanges();
        return facility.Id;
    }

    [Fact]
    public async Task AClientWideRequirement_CountsForTheJobsOwnRequirementsAndForJobsThatListNothing()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (ticket, job, _) = SeedReadyTicket(world);
        var (clientId, _) = SeedClientWithFacility("Mercy Health", null, job);
        var bls = SeedType("BLS");
        var orientation = SeedType("Hospital orientation", 1);
        RequireFromClient(clientId, orientation);

        // The job lists nothing: the client's requirement alone gives the card a pill.
        var onlyClient = await ReadinessFor(ticket);
        Assert.NotNull(onlyClient);
        Assert.Equal(1, onlyClient.Required);
        Assert.Equal(0, onlyClient.Satisfied);
        Assert.Equal("Hospital orientation", Assert.Single(onlyClient.Missing).Name);

        // The job adds its own: both count, and the wallet satisfies one.
        Require(job, bls);
        Give(AdaEmail, bls, expiresOn: Today.AddDays(200));
        var both = await ReadinessFor(ticket);
        Assert.NotNull(both);
        Assert.Equal(2, both.Required);
        Assert.Equal(1, both.Satisfied);
    }

    [Fact]
    public async Task AClientRequirement_IsSatisfiedByTheWallet_LikeAnyOther()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var (clientId, _) = SeedClientWithFacility("Mercy Health", null, job);
        var orientation = SeedType("Hospital orientation");
        RequireFromClient(clientId, orientation);
        Give(AdaEmail, orientation);

        var readiness = await ReadinessFor(ticket);

        Assert.NotNull(readiness);
        Assert.Equal(1, readiness.Satisfied);
        Assert.Empty(readiness.Missing);
    }

    [Fact]
    public async Task AFacilityRequirement_AppliesOnlyToJobsAtThatFacility_ThoughTheClientWideOneAppliesToAll()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var north = SeedReadyTicket(world, "north@candidate.test", "North job");
        var south = SeedReadyTicket(world, "south@candidate.test", "South job");
        var (clientId, northFacility) = SeedClientWithFacility("Mercy Health", "Mercy North", north.JobId);
        SeedFacility(clientId, "Mercy South", south.JobId);
        var tbForm = SeedType("North TB form");
        var consent = SeedType("Consent", 1);
        RequireFromClient(clientId, tbForm, northFacility);
        RequireFromClient(clientId, consent);

        var northReadiness = await ReadinessFor(north.TicketId);
        var southReadiness = await ReadinessFor(south.TicketId);

        Assert.NotNull(northReadiness);
        Assert.Equal(["Consent", "North TB form"], northReadiness.Missing.Select(x => x.Name).Order());
        Assert.Equal(2, northReadiness.Required);
        Assert.NotNull(southReadiness);
        Assert.Equal(1, southReadiness.Required);
        Assert.Equal("Consent", Assert.Single(southReadiness.Missing).Name);
    }

    [Fact]
    public async Task AJobWithoutAFacility_AndAJobAtAnotherClient_AreUnchanged()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var noFacility = SeedReadyTicket(world, "a@candidate.test", "No facility");
        var elsewhere = SeedReadyTicket(world, "b@candidate.test", "Elsewhere");
        var (mercy, _) = SeedClientWithFacility("Mercy Health");
        SeedClientWithFacility("Other Health", null, elsewhere.JobId);
        RequireFromClient(mercy, SeedType("Orientation"));

        Assert.Null(await ReadinessFor(noFacility.TicketId));
        Assert.Null(await ReadinessFor(elsewhere.TicketId));
    }

    [Fact]
    public async Task AClientsNiceToHave_ListsOnTheChecklist_ButNeverCounts()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var (clientId, _) = SeedClientWithFacility("Mercy Health", null, job);
        RequireFromClient(clientId, SeedType("Flu shot"), isRequired: false);

        Assert.Null(await ReadinessFor(ticket));
        var checklist = await BuildReadiness().GetChecklist(ticket);
        var item = Assert.Single(checklist.Items);
        Assert.False(item.IsRequired);
        Assert.Equal(CredentialRequirementSourceConstants.Client, item.Source);
        Assert.Equal(0, checklist.Required);
    }

    [Fact]
    public async Task TheJobsRowWins_WhetherItIsNiceToHaveOverARequiredClientRow_OrRequiredOverANiceToHaveOne()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var (clientId, _) = SeedClientWithFacility("Mercy Health", null, job);
        var tb = SeedType("TB test");
        var flu = SeedType("Flu shot", 1);
        RequireFromClient(clientId, tb);                            // the client requires it, the job calls it nice to have
        Require(job, tb, isRequired: false);
        RequireFromClient(clientId, flu, isRequired: false);        // the client calls it nice to have, the job requires it
        Require(job, flu);

        var readiness = await ReadinessFor(ticket);
        Assert.NotNull(readiness);
        Assert.Equal(1, readiness.Required);
        Assert.Equal("Flu shot", Assert.Single(readiness.Missing).Name);

        var checklist = await BuildReadiness().GetChecklist(ticket);
        Assert.Equal([("Flu shot", true), ("TB test", false)], checklist.Items.Select(x => (x.Name, x.IsRequired)));
        Assert.All(checklist.Items, x => Assert.Equal(CredentialRequirementSourceConstants.Job, x.Source));
    }

    [Fact]
    public async Task TheFacilitysRowBeatsTheClientsOnTheSameType()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var (clientId, facilityId) = SeedClientWithFacility("Mercy Health", null, job);
        var orientation = SeedType("Orientation");
        RequireFromClient(clientId, orientation);
        RequireFromClient(clientId, orientation, facilityId, isRequired: false);

        Assert.Null(await ReadinessFor(ticket));
        var item = Assert.Single((await BuildReadiness().GetChecklist(ticket)).Items);
        Assert.Equal(CredentialRequirementSourceConstants.Facility, item.Source);
        Assert.False(item.IsRequired);
    }

    [Fact]
    public async Task TheChecklist_SaysWhereEachItemComesFrom()
    {
        SignInAsAdmin();
        var (ticket, job, _) = SeedReadyTicket(SeedWorld());
        var (clientId, facilityId) = SeedClientWithFacility("Mercy Health", null, job);
        Require(job, SeedType("BLS", 0));
        RequireFromClient(clientId, SeedType("Consent", 1));
        RequireFromClient(clientId, SeedType("Orientation", 2), facilityId);

        var checklist = await BuildReadiness().GetChecklist(ticket);

        Assert.Equal(3, checklist.Required);
        Assert.Equal(
            [("BLS", CredentialRequirementSourceConstants.Job), ("Consent", CredentialRequirementSourceConstants.Client), ("Orientation", CredentialRequirementSourceConstants.Facility)],
            checklist.Items.Select(x => (x.Name, x.Source)));
    }
}
