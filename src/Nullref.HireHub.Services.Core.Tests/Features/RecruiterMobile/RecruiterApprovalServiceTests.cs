using Nullref.HireHub.Services.Models;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

/// <summary>GET recruiter/approvals and the offer, opening and kickoff decisions (MOBILE-APP-PLAN.md section 5.2).</summary>
public class RecruiterApprovalServiceTests : RecruiterMobileTestBase
{
    private static readonly PermissionConstants[] Approver =
        [PermissionConstants.ApproveOffer, PermissionConstants.ApproveOpenings, PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCompensation];

    // ---------- list ----------

    [Fact]
    public async Task List_Offers_AreThePendingOnesTheCallerMayDecide_WithCompensationAndOldestFirst()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(Approver);
        var first = SeedTicketAt(world, Now.AddDays(-5));
        var second = SeedTicketAt(world, Now.AddDays(-5), candidateId: SeedCandidate("Sam", "Scored"));
        var third = SeedTicketAt(world, Now.AddDays(-5), candidateId: SeedCandidate("Pia", "Pending"));
        var older = SeedPendingOffer(first, Now.AddDays(-3), 90000m);
        SeedPendingOffer(second, Now.AddDays(-2));
        var newer = SeedPendingOffer(third, Now.AddDays(-1), 120000m);
        SeedOffer(first, OfferStatusConstants.Approved, Now.AddDays(10));                      // decided: never listed
        var scored = SeedPanel(second, Now.AddDays(-4), [me]);
        SeedScorecard(scored.KitId!.Value, me, ScorecardRatingConstants.Yes);                  // separation of duties

        var result = await BuildApprovals().List();

        Assert.Equal([older, newer], result.Offers.Select(x => x.OfferId));
        Assert.Equal(90000m, result.Offers[0].CompensationAmount);
        Assert.Equal("Ada Lovelace", result.Offers[0].CandidateName);
        Assert.Equal("Staff Nurse", result.Offers[0].JobTitle);
        Assert.Equal(2, result.Total);
    }

    [Fact]
    public async Task List_WithoutApproveOffer_HasNoOffers_AndWithoutApproveOpenings_NoOpenings()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        SeedPendingOffer(SeedTicketAt(world, Now.AddDays(-1)), Now.AddDays(-1));
        SeedOpening(world.JobId);

        var result = await BuildApprovals().List();

        Assert.Empty(result.Offers);
        Assert.Empty(result.Openings);
        Assert.Equal(0, result.Total);
    }

    [Fact]
    public async Task List_Openings_AreThePendingUnclosedOnes_NotThoseOfAConfidentialJobTheCallerCannotSee()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(PermissionConstants.ApproveOpenings, PermissionConstants.ViewCandidates);
        var secret = SeedJob(world, confidential: true, title: "Secret");
        var pending = SeedOpening(world.JobId, code: "OPN-1");
        SeedOpening(world.JobId, OpeningApprovalStatusConstants.Approved, "OPN-2");
        SeedOpening(world.JobId, OpeningApprovalStatusConstants.Rejected, "OPN-3");
        SeedOpening(secret, code: "OPN-4");

        var result = await BuildApprovals().List();

        var opening = Assert.Single(result.Openings);
        Assert.Equal(pending, opening.OpeningId);
        Assert.Equal("OPN-1", opening.OpeningCode);
        Assert.Equal("Staff Nurse", opening.JobTitle);
    }

    [Fact]
    public async Task List_Kickoffs_AreTheOpenSlotsOfTheRolesTheCallerHolds_AndNothingOnceSigned()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions();
        SeedKickoff(world.JobId, recruiterSigned: Now);
        Grant(me, world.JobId, JobRoleConstants.HiringManager);
        Grant(me, world.JobId, JobRoleConstants.Recruiter);                // signed already
        var closedJob = SeedJob(world, title: "Closed");
        SeedKickoff(closedJob);
        Grant(me, closedJob, JobRoleConstants.Coordinator);
        SetJobOpen(closedJob, false);
        var interviewerJob = SeedJob(world, title: "Not a signing role");
        SeedKickoff(interviewerJob);
        Grant(me, interviewerJob, JobRoleConstants.Interviewer);

        var result = await BuildApprovals().List();

        var kickoff = Assert.Single(result.Kickoffs);
        Assert.Equal(world.JobId, kickoff.JobId);
        Assert.Equal([JobRoleConstants.HiringManager], kickoff.RolesToSign);
        Assert.Equal(1, kickoff.SignedCount);
        Assert.Equal("Fill the ICU", kickoff.Objectives);
    }

    // ---------- offers ----------

    [Fact]
    public async Task ApproveOffer_ApprovesIt_AndRecordsTheCaller()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(Approver);
        var offerId = SeedPendingOffer(SeedTicketAt(world, Now.AddDays(-1)), Now.AddDays(-1));

        var result = await BuildApprovals().ApproveOffer(offerId, new MobileApproveModel());

        Assert.Equal(ApprovalDecisionKindConstants.Offer, result.Kind);
        Assert.Equal("Approved", result.Status);
        using var context = OpenTenantContext();
        var offer = context.Offer.Single(x => x.Id == offerId);
        Assert.Equal(OfferStatusConstants.Approved, offer.Status);
        Assert.Equal(me, offer.ApprovedByUserId);
    }

    [Fact]
    public async Task ApproveOffer_ThatIsNoLongerPending_Is409()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(Approver);
        var offerId = SeedPendingOffer(SeedTicketAt(world, Now.AddDays(-1)), Now.AddDays(-1));
        await BuildApprovals().ApproveOffer(offerId, new MobileApproveModel());

        var again = await Assert.ThrowsAsync<ConflictException>(() => BuildApprovals().ApproveOffer(offerId, new MobileApproveModel()));

        Assert.Equal("offer_not_pending_approval", again.Code);
    }

    [Fact]
    public async Task ApproveOffer_OnACandidateTheCallerScoredOn_Is409SeparationOfDuties()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(Approver);
        var ticket = SeedTicketAt(world, Now.AddDays(-5));
        var offerId = SeedPendingOffer(ticket, Now.AddDays(-1));
        SeedScorecard(SeedPanel(ticket, Now.AddDays(-3), [me]).KitId!.Value, me, ScorecardRatingConstants.Yes);

        var error = await Assert.ThrowsAsync<ConflictException>(() => BuildApprovals().ApproveOffer(offerId, new MobileApproveModel()));

        Assert.Equal("separation_of_duties", error.Code);
        using var context = OpenTenantContext();
        Assert.Equal(OfferStatusConstants.PendingApproval, context.Offer.Single(x => x.Id == offerId).Status);
    }

    [Fact]
    public async Task ApproveOffer_UnknownOffer_OrOneOnAConfidentialJobTheCallerCannotSee_Is404()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(Approver);
        var secret = SeedJob(world, confidential: true, title: "Secret");
        var hidden = SeedPendingOffer(SeedTicketAt(world, Now.AddDays(-1), jobId: secret, candidateId: SeedCandidate("Hidden", "Person")), Now.AddDays(-1));

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildApprovals().ApproveOffer(Guid.NewGuid(), new MobileApproveModel()));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildApprovals().ApproveOffer(hidden, new MobileApproveModel()));
    }

    [Fact]
    public async Task RejectOffer_NeedsANote_AndStoresItAsTheReason()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(Approver);
        var offerId = SeedPendingOffer(SeedTicketAt(world, Now.AddDays(-1)), Now.AddDays(-1));

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildApprovals().RejectOffer(offerId, new MobileRejectApprovalModel { Note = "  " }));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildApprovals().RejectOffer(offerId, new MobileRejectApprovalModel { Note = new string('x', 501) }));

        var result = await BuildApprovals().RejectOffer(offerId, new MobileRejectApprovalModel { Note = " Over budget " });

        Assert.Equal("Rejected", result.Status);
        using var context = OpenTenantContext();
        var offer = context.Offer.Single(x => x.Id == offerId);
        Assert.Equal("Over budget", offer.RejectionReason);
        Assert.Equal(me, offer.RejectedByUserId);
    }

    // ---------- openings ----------

    [Fact]
    public async Task ApproveOpening_Approves_AndASecondDecisionIs409()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(Approver);
        var openingId = SeedOpening(world.JobId);

        var result = await BuildApprovals().ApproveOpening(openingId, new MobileApproveModel());

        Assert.Equal(ApprovalDecisionKindConstants.Opening, result.Kind);
        Assert.Equal("Approved", result.Status);
        using (var context = OpenTenantContext())
        {
            var opening = context.Opening.Single(x => x.Id == openingId);
            Assert.Equal(me, opening.ApprovedByUserId);
            Assert.NotNull(opening.OpenedAt);
        }

        var again = await Assert.ThrowsAsync<ConflictException>(() => BuildApprovals().ApproveOpening(openingId, new MobileApproveModel()));
        Assert.Equal("opening_not_pending_approval", again.Code);
        await Assert.ThrowsAsync<ConflictException>(() => BuildApprovals().RejectOpening(openingId, new MobileRejectApprovalModel { Note = "late" }));
    }

    [Fact]
    public async Task RejectOpening_NeedsANote_AndStoresItAsTheCloseReason()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(Approver);
        var openingId = SeedOpening(world.JobId);

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildApprovals().RejectOpening(openingId, new MobileRejectApprovalModel { Note = "" }));
        var result = await BuildApprovals().RejectOpening(openingId, new MobileRejectApprovalModel { Note = "No budget" });

        Assert.Equal("Rejected", result.Status);
        using var context = OpenTenantContext();
        var opening = context.Opening.Single(x => x.Id == openingId);
        Assert.Equal(OpeningApprovalStatusConstants.Rejected, opening.ApprovalStatus);
        Assert.Equal("No budget", opening.CloseReason);
    }

    [Fact]
    public async Task ApproveOpening_UnknownOrOnAHiddenConfidentialJob_Is404()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(Approver);
        var secret = SeedJob(world, confidential: true, title: "Secret");
        var hidden = SeedOpening(secret);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildApprovals().ApproveOpening(Guid.NewGuid(), new MobileApproveModel()));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildApprovals().ApproveOpening(hidden, new MobileApproveModel()));
    }

    // ---------- kickoffs ----------

    [Fact]
    public async Task SignKickoff_SignsTheSlotOfTheRoleTheCallerHolds()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        SeedKickoff(world.JobId);
        Grant(me, world.JobId, JobRoleConstants.HiringManager);

        var result = await BuildApprovals().SignKickoff(world.JobId, new MobileSignKickoffModel { Role = JobRoleConstants.HiringManager });

        Assert.Equal(ApprovalDecisionKindConstants.Kickoff, result.Kind);
        Assert.Equal("Signed", result.Status);
        using var context = OpenTenantContext();
        var kickoff = context.JobKickoff.Single(x => x.JobId == world.JobId);
        Assert.NotNull(kickoff.HiringManagerApprovedAt);
        Assert.Equal(me, kickoff.HiringManagerApprovedByUserId);
        Assert.Null(kickoff.RecruiterApprovedAt);
    }

    [Fact]
    public async Task SignKickoff_WithoutTheRole_Is403_WhenAlreadySigned_409_AndWithoutAKickoff_404()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        Grant(me, world.JobId, JobRoleConstants.Coordinator);
        var other = SeedJob(world, title: "No kickoff");
        Grant(me, other, JobRoleConstants.Coordinator);
        SeedKickoff(world.JobId, coordinatorSigned: Now);

        var forbidden = await Assert.ThrowsAsync<CodedForbiddenException>(() => BuildApprovals().SignKickoff(world.JobId, new MobileSignKickoffModel { Role = JobRoleConstants.Recruiter }));
        var signed = await Assert.ThrowsAsync<ConflictException>(() => BuildApprovals().SignKickoff(world.JobId, new MobileSignKickoffModel { Role = JobRoleConstants.Coordinator }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildApprovals().SignKickoff(other, new MobileSignKickoffModel { Role = JobRoleConstants.Coordinator }));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildApprovals().SignKickoff(world.JobId, new MobileSignKickoffModel { Role = JobRoleConstants.Interviewer }));

        Assert.Equal("not_job_role_holder", forbidden.Code);
        Assert.Equal("kickoff_already_signed", signed.Code);
    }
}
