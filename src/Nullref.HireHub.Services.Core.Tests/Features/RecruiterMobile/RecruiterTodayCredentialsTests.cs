using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

/// <summary>The Today feed's "credentials expiring" card (M13, MOBILE-APP-PLAN.md section 6.3): documents of the candidates on MY open jobs that are expiring (30 days or fewer) or expired in the last 30 days, soonest first,
/// without rejected or renewed ones, never in hiring-manager mode.</summary>
public class RecruiterTodayCredentialsTests : RecruiterMobileTestBase
{
    private static readonly PermissionConstants[] RecruiterPermissions =
        [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage];

    private static readonly DateOnly Day = DateOnly.FromDateTime(Now);

    private Guid TypeId(string name)
    {
        using var context = OpenTenantContext();
        return context.CredentialType.AsNoTracking().Single(x => x.Name == name).Id;
    }

    private Guid GiveEmail(Guid candidateId, string email)
    {
        using var context = OpenTenantContext();
        context.Candidate.Single(x => x.Id == candidateId).Email = email;
        var party = new TenantEntity.Party { CandidateEmail = email };
        context.Party.Add(party);
        context.SaveChanges();
        return party.Id;
    }

    private Guid AddCredential(Guid partyId, string type, DateOnly? expires, CandidateCredentialStatusConstants status = CandidateCredentialStatusConstants.Verified)
    {
        using var context = OpenTenantContext();
        var credential = new TenantEntity.CandidateCredential
        {
            PartyId = partyId, CredentialTypeId = TypeId(type), ExpiresOn = expires, Status = status, DocumentId = Guid.NewGuid(), FileName = "f.pdf", ContentType = "application/pdf",
        };
        context.CandidateCredential.Add(credential);
        context.SaveChanges();
        return credential.Id;
    }

    private (World World, Guid Me, Guid Party) Arrange()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(RecruiterPermissions);
        SetRecruiter(world.JobId, me);
        var party = GiveEmail(world.CandidateId, "ada@example.com");
        SeedTicketAt(world, Now.AddDays(-3));
        return (world, me, party);
    }

    [Fact]
    public async Task TheCard_ListsExpiringAndRecentlyExpiredDocuments_SoonestFirst_WithExactTotals()
    {
        var (_, _, party) = Arrange();
        var later = AddCredential(party, "BLS", Day.AddDays(25));
        var expired = AddCredential(party, "ACLS", Day.AddDays(-4));
        var soon = AddCredential(party, "PALS", Day.AddDays(2), CandidateCredentialStatusConstants.Submitted);
        AddCredential(party, "NRP", Day.AddDays(31));          // not yet
        AddCredential(party, "TNCC", Day.AddDays(-31));        // too long ago
        AddCredential(party, "Other", null);                   // no expiry

        var today = await BuildToday().GetAt(Now, null);

        Assert.Equal(3, today.CredentialsExpiringTotal);
        Assert.Equal([expired, soon, later], today.CredentialsExpiring.Select(x => x.CredentialId));
        var first = today.CredentialsExpiring[0];
        Assert.Equal("Ada Lovelace", first.CandidateName);
        Assert.Equal("ACLS", first.TypeName);
        Assert.True(first.IsExpired);
        Assert.Equal(-4, first.DaysLeft);
        Assert.Equal(2, today.CredentialsExpiring[1].DaysLeft);
        Assert.False(today.CredentialsExpiring[1].IsExpired);
        Assert.Equal(CandidateCredentialStatusConstants.Submitted, today.CredentialsExpiring[1].Status);
        Assert.True(today.ActionCount >= 3);
    }

    [Fact]
    public async Task RejectedDocuments_AndOnesRenewedByALaterDocumentOfTheSameType_AreNotListed()
    {
        var (_, _, party) = Arrange();
        AddCredential(party, "BLS", Day.AddDays(3), CandidateCredentialStatusConstants.Rejected);
        AddCredential(party, "ACLS", Day.AddDays(3));
        AddCredential(party, "ACLS", Day.AddDays(500));           // the renewal
        AddCredential(party, "PALS", Day.AddDays(3));
        AddCredential(party, "PALS", Day.AddDays(10));            // two expiring: only the one that lasts longest

        var today = await BuildToday().GetAt(Now, null);

        var item = Assert.Single(today.CredentialsExpiring, x => x.TypeName == "PALS");
        Assert.Equal(10, item.DaysLeft);
        Assert.Equal(["PALS"], today.CredentialsExpiring.Select(x => x.TypeName));
        Assert.Equal(1, today.CredentialsExpiringTotal);
    }

    [Fact]
    public async Task OnlyCandidatesOnMyOpenJobsCount_NotOtherRecruitersCandidatesOrClosedJobs()
    {
        var (world, me, _) = Arrange();
        var other = SeedJob(world, title: "Someone else's job");
        var closed = SeedJob(world, title: "Closed job");
        SetRecruiter(closed, me);
        SetJobOpen(closed, false);

        var strangerCandidate = SeedCandidate("Stranger", "Danger");
        var strangerParty = GiveEmail(strangerCandidate, "stranger@example.com");
        SeedTicketAt(world, Now.AddDays(-2), jobId: other, candidateId: strangerCandidate);
        var closedCandidate = SeedCandidate("Closed", "Case");
        var closedParty = GiveEmail(closedCandidate, "closed@example.com");
        SeedTicketAt(world, Now.AddDays(-2), jobId: closed, candidateId: closedCandidate);
        AddCredential(strangerParty, "BLS", Day.AddDays(3));
        AddCredential(closedParty, "BLS", Day.AddDays(3));

        var today = await BuildToday().GetAt(Now, null);

        Assert.Empty(today.CredentialsExpiring);
        Assert.Equal(0, today.CredentialsExpiringTotal);
    }

    [Fact]
    public async Task InHiringManagerMode_TheCardIsNotFilled()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        Grant(me, world.JobId, JobRoleConstants.HiringManager);
        var party = GiveEmail(world.CandidateId, "ada@example.com");
        SeedTicketAt(world, Now.AddDays(-3));
        AddCredential(party, "BLS", Day.AddDays(3));

        var today = await BuildToday().GetAt(Now, null);

        Assert.True(today.IsHiringManagerMode);
        Assert.Empty(today.CredentialsExpiring);
    }

    [Fact]
    public async Task TheCardCapsAtTheSectionCap_ButKeepsTheRealTotal()
    {
        var (_, _, party) = Arrange();
        var types = new[] { "BLS", "ACLS", "PALS", "NRP", "TNCC", "Board certification", "DEA registration", "TB test (PPD or QuantiFERON)", "Influenza (flu) vaccination", "Fit test (N95)", "Driver's licence", "Compact (NLC) licence" };
        for (var i = 0; i < types.Length; i++)
            AddCredential(party, types[i], Day.AddDays(i));

        var today = await BuildToday().GetAt(Now, null);

        Assert.Equal(12, today.CredentialsExpiringTotal);
        Assert.Equal(10, today.CredentialsExpiring.Count);
        Assert.Equal(0, today.CredentialsExpiring[0].DaysLeft);
        _ = CredentialExpiry.ExpiringWithinDays;
    }
}
