namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

/// <summary>The referral source on the candidate card (MOBILE-APP-PLAN.md section 11 phase 3): who referred each application, by the name on their own profile, and how far it got.</summary>
public class RecruiterCandidateCardReferralTests : RecruiterMobileTestBase
{
    private static readonly PermissionConstants[] RecruiterPermissions =
        [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage, PermissionConstants.EditCandidates];

    private Guid Referrer(string email, string? first, string? last)
    {
        using var context = OpenTenantContext();
        var party = new TenantEntity.Party { CandidateEmail = email };
        context.Party.Add(party);
        if (first != null)
            context.Candidate.Add(new TenantEntity.Candidate { FirstName = first, LastName = last!, Email = email.ToUpperInvariant() });
        context.SaveChanges();
        return party.Id;
    }

    private void Link(Guid referrer, Guid ticketId, ReferralStatusConstants status)
    {
        using var context = OpenTenantContext();
        context.Referral.Add(new TenantEntity.Referral
        {
            ReferrerPartyId = referrer, TicketId = ticketId, Status = status, Code = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(), CreatedAt = DateTime.UtcNow, StatusChangedAt = DateTime.UtcNow,
        });
        context.SaveChanges();
    }

    [Fact]
    public async Task Card_ShowsWhoReferredAnApplication_ByTheirProfileName_AndAGenericLabelWhenThereIsNone()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(RecruiterPermissions);
        var referred = SeedTicket(world);
        var otherJob = SeedJob(world, title: "ER RN");
        var viaUnknown = SeedTicket(world, jobId: otherJob);
        SeedTicket(world, jobId: SeedJob(world, title: "No referral here"));
        Link(Referrer("nia@example.com", "Nia", "Nurse"), referred, ReferralStatusConstants.Applied);
        Link(Referrer("ghost@example.com", null, null), viaUnknown, ReferralStatusConstants.Applied);

        var card = await BuildCandidates().Get(world.CandidateId);

        Assert.Equal(2, card.Referrals.Count);
        var known = card.Referrals.Single(x => x.TicketId == referred);
        Assert.Equal("Nia Nurse", known.ReferrerName);
        Assert.Equal("Staff Nurse", known.JobTitle);
        Assert.Equal(ReferralStatusConstants.Applied, known.Status);
        Assert.Equal("A candidate", card.Referrals.Single(x => x.TicketId == viaUnknown).ReferrerName);
    }

    [Fact]
    public async Task Card_ShowsAHiredApplicationsReferralAsHired_AndNoReferralsWhenThereAreNone()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(RecruiterPermissions);
        var hired = SeedTicket(world, stageId: world.HiredStageId);

        Assert.Empty((await BuildCandidates().Get(world.CandidateId)).Referrals);

        Link(Referrer("nia@example.com", "Nia", "Nurse"), hired, ReferralStatusConstants.Applied);

        Assert.Equal(ReferralStatusConstants.Hired, (await BuildCandidates().Get(world.CandidateId)).Referrals.Single().Status);
    }
}
