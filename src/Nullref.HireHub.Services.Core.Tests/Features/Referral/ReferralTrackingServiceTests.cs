using Nullref.HireHub.Services.Core.Features.Notification.Utilities;
using Nullref.HireHub.Services.Core.Features.Referral.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Referral;

/// <summary>What happens to a link once shared: opened, applied through (source, ticket, notification), the anti-abuse rules at apply time, hired and expired by the idempotent sweep.</summary>
public class ReferralTrackingServiceTests : ReferralTestBase
{
    [Fact]
    public async Task AnApplicationWithAGoodCode_IsTiedToTheReferrer_TaggedReferral_AndTheReferrerIsTold()
    {
        var jobId = SeedJob();
        var link = await MakeLink(jobId);

        var applied = await Apply(jobId, link.Code);

        var row = ReferralOf(link.Code);
        Assert.Equal(ReferralStatusConstants.Applied, row.Status);
        Assert.Equal(applied.TicketId, row.TicketId);
        Assert.Equal("Referral", TicketRow(applied.TicketId).Source);
        Assert.Equal("Referral", CandidateSource(Applicant));

        var update = Assert.Single(Updates());
        Assert.Equal(CandidateParty(CandidateEmail), update.PartyId);
        Assert.Equal(NotificationRoutes.CandidateReferrals, update.DataJson["route"]);
        Assert.Equal("Applied", update.DataJson["status"]);
        Assert.DoesNotContain("Pat", update.Title + update.Body);
        Assert.DoesNotContain(Applicant, update.Title + update.Body);
    }

    [Fact]
    public async Task ACodeIsMatchedWhateverItsCase_AndAGeneralLinkWorksForAnyJob()
    {
        var jobId = SeedJob();
        var link = await MakeLink();

        var applied = await Apply(jobId, link.Code.ToLowerInvariant());

        Assert.Equal(applied.TicketId, ReferralOf(link.Code).TicketId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("AAAAAAAAAAAA")]
    public async Task ABadOrUnknownCode_IsIgnored_TheApplicationGoesAheadAsACareerSiteOne(string? code)
    {
        var jobId = SeedJob();
        await MakeLink(jobId);

        var applied = await Apply(jobId, code);

        Assert.Equal("Career Site", TicketRow(applied.TicketId).Source);
        Assert.Equal("Career Site", CandidateSource(Applicant));
        Assert.Null(Referrals().Single().TicketId);
        Assert.Empty(Updates());
    }

    [Fact]
    public async Task ALinkForAnotherJob_IsIgnored()
    {
        var forJob = SeedJob("ICU RN");
        var otherJob = SeedJob("ER RN", specialty: "ER");
        var link = await MakeLink(forJob);

        var applied = await Apply(otherJob, link.Code);

        Assert.Equal("Career Site", TicketRow(applied.TicketId).Source);
        Assert.Equal(ReferralStatusConstants.Created, ReferralOf(link.Code).Status);
    }

    [Fact]
    public async Task TheReferrerApplyingThroughTheirOwnLink_IsNotAReferral_WhateverTheCaseOfTheEmail()
    {
        var jobId = SeedJob();
        var link = await MakeLink(jobId);

        var applied = await Apply(jobId, link.Code, email: "NIA@Example.com", first: "Nia", last: "Nurse");

        Assert.Equal("Career Site", TicketRow(applied.TicketId).Source);
        Assert.Null(ReferralOf(link.Code).TicketId);
        Assert.Empty(Updates());
    }

    [Fact]
    public async Task AnExpiredLink_IsIgnored()
    {
        var jobId = SeedJob();
        var link = await MakeLink(jobId);
        Age(link.Code, 100);
        await BuildTracking().Reconcile(DateTime.UtcNow);
        Assert.Equal(ReferralStatusConstants.Expired, ReferralOf(link.Code).Status);

        var applied = await Apply(jobId, link.Code);

        Assert.Equal("Career Site", TicketRow(applied.TicketId).Source);
        Assert.Equal(ReferralStatusConstants.Expired, ReferralOf(link.Code).Status);
    }

    [Fact]
    public async Task ASharedLink_BringsSeveralPeople_EachGetsARowOfTheSameReferrer_TheFirstKeepsTheOriginal()
    {
        var jobId = SeedJob();
        var link = await MakeLink(jobId);

        var first = await Apply(jobId, link.Code, "pat@example.com");
        var second = await Apply(jobId, link.Code, "sam@example.com", "Sam", "Second");

        var rows = Referrals();
        Assert.Equal(2, rows.Count);
        var original = ReferralOf(link.Code);
        Assert.Equal(first.TicketId, original.TicketId);
        var sibling = rows.Single(x => x.Id != original.Id);
        Assert.Equal(second.TicketId, sibling.TicketId);
        Assert.Equal(original.ReferrerPartyId, sibling.ReferrerPartyId);
        Assert.Equal(jobId, sibling.JobId);
        Assert.NotEqual(original.Code, sibling.Code);
        Assert.Equal(ReferralStatusConstants.Applied, sibling.Status);
        Assert.Equal("Referral", TicketRow(second.TicketId).Source);
        Assert.Equal(2, Updates().Count);
    }

    [Fact]
    public async Task Opened_MovesCreatedToOpened_Once_AndNeverBackwards()
    {
        var jobId = SeedJob();
        var link = await MakeLink(jobId);
        var tracking = BuildTracking();

        await tracking.RecordOpened(link.Code.ToLowerInvariant());
        var opened = ReferralOf(link.Code);
        Assert.Equal(ReferralStatusConstants.Opened, opened.Status);

        await tracking.RecordOpened(link.Code);
        Assert.Equal(opened.StatusChangedAt, ReferralOf(link.Code).StatusChangedAt);

        await Apply(jobId, link.Code);
        await tracking.RecordOpened(link.Code);
        Assert.Equal(ReferralStatusConstants.Applied, ReferralOf(link.Code).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("nonsense")]
    [InlineData("AAAAAAAAAAAA")]
    public async Task Opened_WithAnUnknownCode_DoesNothing_AndSaysNothing(string? code)
    {
        await MakeLink();

        await BuildTracking().RecordOpened(code);

        Assert.Equal(ReferralStatusConstants.Created, Referrals().Single().Status);
    }

    [Fact]
    public async Task TheSweep_MarksAHiredApplicationHired_AndTellsTheReferrerExactlyOnce()
    {
        var jobId = SeedJob();
        var link = await MakeLink(jobId);
        var applied = await Apply(jobId, link.Code);
        var tracking = BuildTracking();

        Assert.Equal(0, await tracking.Reconcile(DateTime.UtcNow));
        Assert.Equal(ReferralStatusConstants.Applied, ReferralOf(link.Code).Status);

        Hire(applied.TicketId);
        Assert.Equal(1, await tracking.Reconcile(DateTime.UtcNow));

        Assert.Equal(ReferralStatusConstants.Hired, ReferralOf(link.Code).Status);
        var hiredNotes = Updates().Where(x => x.DataJson["status"] == "Hired").ToList();
        Assert.Single(hiredNotes);
        Assert.Equal(CandidateParty(CandidateEmail), hiredNotes[0].PartyId);

        Assert.Equal(0, await tracking.Reconcile(DateTime.UtcNow));
        Assert.Equal(0, await BuildTracking().Reconcile(DateTime.UtcNow.AddDays(1)));
        Assert.Single(Updates().Where(x => x.DataJson["status"] == "Hired"));
    }

    [Fact]
    public async Task TheSweep_LeavesARejectedOrStillActiveApplicationAlone()
    {
        var jobId = SeedJob();
        var link = await MakeLink(jobId);
        var applied = await Apply(jobId, link.Code);
        var rejected = AddStage(jobId, StageKindConstants.Rejected, null, 91);
        MoveTicket(applied.TicketId, rejected, DateTime.UtcNow);

        Assert.Equal(0, await BuildTracking().Reconcile(DateTime.UtcNow));

        Assert.Equal(ReferralStatusConstants.Applied, ReferralOf(link.Code).Status);
    }

    [Fact]
    public async Task TheSweep_ExpiresAnUnusedLinkAfterNinetyDays_ButNotAUsedOne_AndIsIdempotent()
    {
        var jobId = SeedJob();
        var unused = await MakeLink(hint: "a@example.com");
        var opened = await MakeLink(hint: "b@example.com");
        await BuildTracking().RecordOpened(opened.Code);
        var young = await MakeLink(hint: "c@example.com");
        var used = await MakeLink(jobId);
        await Apply(jobId, used.Code);
        Age(unused.Code, ReferralTrackingService.ExpireAfterDays + 1);
        Age(opened.Code, ReferralTrackingService.ExpireAfterDays + 1);
        Age(used.Code, ReferralTrackingService.ExpireAfterDays + 1);
        Age(young.Code, ReferralTrackingService.ExpireAfterDays - 1);

        Assert.Equal(2, await BuildTracking().Reconcile(DateTime.UtcNow));

        Assert.Equal(ReferralStatusConstants.Expired, ReferralOf(unused.Code).Status);
        Assert.Equal(ReferralStatusConstants.Expired, ReferralOf(opened.Code).Status);
        Assert.Equal(ReferralStatusConstants.Created, ReferralOf(young.Code).Status);
        Assert.Equal(ReferralStatusConstants.Applied, ReferralOf(used.Code).Status);
        Assert.Equal(0, await BuildTracking().Reconcile(DateTime.UtcNow));
    }

    [Fact]
    public void TheReferralNotificationType_IsACandidateType()
    {
        Assert.True(NotificationTypes.IsCandidateType(NotificationTypeConstants.ReferralUpdate));
        Assert.Contains(NotificationTypeConstants.ReferralUpdate, NotificationTypes.Candidate);
        Assert.DoesNotContain(NotificationTypeConstants.ReferralUpdate, NotificationTypes.Recruiter);
    }
}
