using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

/// <summary>GET recruiter/interviews: the caller's schedule with location, candidate summary and scorecard state (MOBILE-APP-PLAN.md section 5.2).</summary>
public class RecruiterInterviewServiceTests : RecruiterMobileTestBase
{
    private (World World, Guid Me, Guid Ticket) Setup()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        return (world, me, SeedTicketAt(world, Now.AddDays(-10)));
    }

    [Fact]
    public async Task List_DefaultsToTheNextSevenDays_InTimeOrder_OnlyMyScheduledPanels()
    {
        var (_, me, ticket) = Setup();
        var other = SeedUser("Olga");
        var later = SeedPanel(ticket, Now.AddDays(3), [me, other]);
        var sooner = SeedPanel(ticket, Now.AddHours(2), [me]);
        SeedPanel(ticket, Now.AddDays(8), [me]);                                                   // beyond the window
        SeedPanel(ticket, Now.AddHours(-3), [me]);                                                 // already started
        SeedPanel(ticket, Now.AddDays(1), [other]);                                                // not mine
        SeedPanel(ticket, Now.AddDays(1), [me], status: InterviewPanelStatusConstants.Cancelled);  // cancelled

        var result = await BuildInterviews().ListAt(Now, new MobileInterviewsQueryModel());

        Assert.Equal(Now, result.From);
        Assert.Equal(Now.AddDays(7), result.To);
        Assert.Equal([sooner.PanelId, later.PanelId], result.Items.Select(x => x.InterviewPanelId));
        var item = result.Items[1];
        Assert.Equal("Ada Lovelace", item.CandidateName);
        Assert.Equal("Staff Nurse", item.JobTitle);
        Assert.Equal("Phone screen", item.StageName);
        Assert.Equal(Now.AddDays(3), item.ScheduledStart);
        Assert.Equal(["Olga User"], item.OtherInterviewers);
        Assert.Empty(result.Items[0].OtherInterviewers);
    }

    [Fact]
    public async Task List_AHttpsLocationIsAJoinLink_AnAddressIsNot()
    {
        var (_, me, ticket) = Setup();
        var video = SeedPanel(ticket, Now.AddHours(1), [me]);
        var room = SeedPanel(ticket, Now.AddHours(3), [me]);
        SetPanelLocation(video.PanelId, " https://meet.example.com/abc ");
        SetPanelLocation(room.PanelId, "Room 4, 12 Main Street");

        var result = await BuildInterviews().ListAt(Now, new MobileInterviewsQueryModel());

        Assert.Equal("https://meet.example.com/abc", result.Items[0].JoinUrl);
        Assert.Null(result.Items[1].JoinUrl);
        Assert.Equal("Room 4, 12 Main Street", result.Items[1].Location);
        Assert.Null(RecruiterInterviewService.JoinUrlOf("javascript:alert(1)"));
        Assert.Null(RecruiterInterviewService.JoinUrlOf("  "));
    }

    [Fact]
    public async Task List_ScorecardState_FollowsMyDraftAndSubmission_AndDueMeansOverWithoutASubmission()
    {
        var (_, me, ticket) = Setup();
        var noKit = SeedPanel(ticket, Now.AddHours(1), [me], withKit: false);
        var notStarted = SeedPanel(ticket, Now.AddHours(2), [me]);
        var draft = SeedPanel(ticket, Now.AddHours(3), [me]);
        var submitted = SeedPanel(ticket, Now.AddHours(4), [me]);
        SeedScorecard(draft.KitId!.Value, me, null, ScorecardSubmissionStatusConstants.Draft);
        SeedScorecard(submitted.KitId!.Value, me, ScorecardRatingConstants.Yes);

        var result = await BuildInterviews().ListAt(Now, new MobileInterviewsQueryModel());

        Assert.Equal(
            [InterviewScorecardStateConstants.NotAvailable, InterviewScorecardStateConstants.NotStarted, InterviewScorecardStateConstants.Draft, InterviewScorecardStateConstants.Submitted],
            result.Items.Select(x => x.ScorecardState));
        Assert.All(result.Items, x => Assert.False(x.ScorecardDue));          // none is over yet
        Assert.Equal([noKit.PanelId, notStarted.PanelId, draft.PanelId, submitted.PanelId], result.Items.Select(x => x.InterviewPanelId));
    }

    [Fact]
    public async Task List_ScorecardsDue_AreFinishedInterviewsWithAKitAndNoSubmission_WhateverTheWindow()
    {
        var (_, me, ticket) = Setup();
        var owed = SeedPanel(ticket, Now.AddDays(-2), [me]);
        var draft = SeedPanel(ticket, Now.AddDays(-3), [me]);
        SeedScorecard(draft.KitId!.Value, me, null, ScorecardSubmissionStatusConstants.Draft);
        SeedScorecard(SeedPanel(ticket, Now.AddDays(-4), [me]).KitId!.Value, me, ScorecardRatingConstants.No);
        SeedPanel(ticket, Now.AddDays(-5), [me], withKit: false);
        SeedPanel(ticket, Now.AddDays(-90), [me]);

        var result = await BuildInterviews().ListAt(Now, new MobileInterviewsQueryModel());

        Assert.Empty(result.Items);
        Assert.Equal([draft.PanelId, owed.PanelId], result.ScorecardsDue.Select(x => x.InterviewPanelId));
        Assert.All(result.ScorecardsDue, x => Assert.True(x.ScorecardDue));
        Assert.Equal(InterviewScorecardStateConstants.Draft, result.ScorecardsDue[0].ScorecardState);
    }

    [Fact]
    public async Task List_AWindowInThePast_ShowsHistory_WithTheDueFlag()
    {
        var (_, me, ticket) = Setup();
        var past = SeedPanel(ticket, Now.AddDays(-2), [me]);

        var result = await BuildInterviews().ListAt(Now, new MobileInterviewsQueryModel { From = Now.AddDays(-7), To = Now });

        var item = Assert.Single(result.Items);
        Assert.Equal(past.PanelId, item.InterviewPanelId);
        Assert.True(item.ScorecardDue);
    }

    [Fact]
    public async Task List_AnInvertedOrTooLongWindow_Is422()
    {
        Setup();

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildInterviews().ListAt(Now, new MobileInterviewsQueryModel { From = Now, To = Now.AddDays(-1) }));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildInterviews().ListAt(Now, new MobileInterviewsQueryModel { From = Now, To = Now.AddDays(63) }));
        await BuildInterviews().ListAt(Now, new MobileInterviewsQueryModel { From = Now, To = Now.AddDays(62) });
    }
}
