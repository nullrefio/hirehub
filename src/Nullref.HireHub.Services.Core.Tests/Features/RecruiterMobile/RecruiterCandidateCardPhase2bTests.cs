using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

/// <summary>The phase 2b additions of the candidate card (MOBILE-APP-PLAN.md sections 6.3 and 6.4): the candidate's availability with "Last confirmed", and the credential checklist of each open application.</summary>
public class RecruiterCandidateCardPhase2bTests : RecruiterMobileTestBase
{
    private const string Email = "ada@example.com";

    private static readonly PermissionConstants[] RecruiterPermissions =
        [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage, PermissionConstants.EditCandidates];

    private World SignedInWorld()
    {
        var world = SeedWorld();
        using (var context = OpenTenantContext())
        {
            context.Candidate.Single(x => x.Id == world.CandidateId).Email = "Ada@Example.com";
            context.SaveChanges();
        }

        SignInAsUserWithPermissions(RecruiterPermissions);
        return world;
    }

    private Guid TypeIdOf(string name)
    {
        BuildTypes().List(false).GetAwaiter().GetResult();
        using var context = OpenTenantContext();
        return context.CredentialType.Single(x => x.Name == name).Id;
    }

    private CredentialTypeService BuildTypes() => GetService<CredentialTypeService>();

    private Guid Party()
    {
        using var context = OpenTenantContext();
        var party = context.Party.SingleOrDefault(x => x.CandidateEmail == Email);
        if (party == null)
        {
            party = new TenantEntity.Party { CandidateEmail = Email };
            context.Party.Add(party);
            context.SaveChanges();
        }

        return party.Id;
    }

    private void Require(Guid jobId, string type, bool required = true)
    {
        var typeId = TypeIdOf(type);
        using var context = OpenTenantContext();
        context.JobCredentialRequirement.Add(new TenantEntity.JobCredentialRequirement { JobId = jobId, CredentialTypeId = typeId, IsRequired = required });
        context.SaveChanges();
    }

    private void Hold(string type, CandidateCredentialStatusConstants status, DateOnly? expires = null)
    {
        var typeId = TypeIdOf(type);
        var party = Party();
        using var context = OpenTenantContext();
        context.CandidateCredential.Add(new TenantEntity.CandidateCredential
        {
            PartyId = party, CredentialTypeId = typeId, Status = status, ExpiresOn = expires, DocumentId = Guid.NewGuid(), FileName = "x.pdf", ContentType = "application/pdf", SizeBytes = 10,
        });
        context.SaveChanges();
    }

    [Fact]
    public async Task Card_ShowsTheChecklistOfEachOpenApplicationWhoseJobAsksForDocuments_WithTheCandidatesProgress()
    {
        var world = SignedInWorld();
        var ticket = SeedTicket(world);
        Require(world.JobId, "BLS");
        Require(world.JobId, "ACLS");
        Require(world.JobId, "MMR immunisation", required: false);
        Hold("BLS", CandidateCredentialStatusConstants.Verified, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(100));
        Hold("MMR immunisation", CandidateCredentialStatusConstants.Submitted);

        var card = await BuildCandidates().Get(world.CandidateId);

        var entry = Assert.Single(card.Checklists);
        Assert.Equal((ticket, world.JobId, "Staff Nurse"), (entry.TicketId, entry.JobId, entry.JobTitle));
        Assert.Equal((2, 1, 1), (entry.Checklist.RequiredCount, entry.Checklist.DoneCount, entry.Checklist.VerifiedCount));
        Assert.Equal(new[] { "ACLS", "BLS", "MMR immunisation" }.Order(), entry.Checklist.Items.Select(x => x.TypeName).Order());
        Assert.Equal(CredentialChecklistStateConstants.Missing, entry.Checklist.Items.Single(x => x.TypeName == "ACLS").State);
        Assert.Equal(CredentialChecklistStateConstants.Verified, entry.Checklist.Items.Single(x => x.TypeName == "BLS").State);
    }

    [Fact]
    public async Task Card_LeavesOutJobsWithoutRequirements_AndClosedApplications()
    {
        var world = SignedInWorld();
        SeedTicket(world);
        var other = SeedJob(world, title: "Closed job");
        SeedTicket(world, stageId: world.HiredStageId, jobId: other);
        Require(other, "BLS");

        var card = await BuildCandidates().Get(world.CandidateId);

        Assert.Equal(2, card.Applications.Count);
        Assert.Empty(card.Checklists);
    }

    [Fact]
    public async Task Card_ShowsTheAvailabilityWithLastConfirmed_OrAnEmptyOneWhenThereIsNone()
    {
        var world = SignedInWorld();
        SeedTicket(world);

        Assert.False((await BuildCandidates().Get(world.CandidateId)).Availability.Exists);

        var party = Party();
        using (var context = OpenTenantContext())
        {
            context.CandidateAvailability.Add(new TenantEntity.CandidateAvailability
            {
                PartyId = party,
                Windows = [new TenantEntity.AvailabilityWindow { From = new DateOnly(2027, 2, 1), To = new DateOnly(2027, 4, 30) }],
                PreferredStates = ["TX"],
                Shift = CandidateShiftPreferenceConstants.Day,
                MinRate = 55m,
                RatePeriod = CompensationPeriodConstants.Hourly,
                Specialties = ["ICU"],
                TravelPreference = CandidateTravelPreferenceConstants.Travel,
                ConfirmedAt = DateTime.UtcNow.AddDays(-33),
            });
            context.SaveChanges();
        }

        var availability = (await BuildCandidates().Get(world.CandidateId)).Availability;

        Assert.True(availability.Exists);
        Assert.Equal(["TX"], availability.PreferredStates);
        Assert.Equal(new DateOnly(2027, 2, 1), availability.Windows.Single().From);
        Assert.Equal(33, availability.DaysSinceConfirmed);
        Assert.True(availability.IsStale);
        Assert.Equal(CandidateTravelPreferenceConstants.Travel, availability.TravelPreference);
    }

    [Fact]
    public async Task Card_ForACandidateWithoutAnEmail_HasNoAvailabilityAndNoChecklistProgress()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(RecruiterPermissions);
        SeedTicket(world);
        Require(world.JobId, "BLS");

        var card = await BuildCandidates().Get(world.CandidateId);

        Assert.False(card.Availability.Exists);
        var entry = Assert.Single(card.Checklists);
        Assert.Equal((1, 0), (entry.Checklist.RequiredCount, entry.Checklist.DoneCount));
    }
}
