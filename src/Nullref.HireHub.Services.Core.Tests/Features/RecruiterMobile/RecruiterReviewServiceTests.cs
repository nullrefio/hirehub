using Nullref.HireHub.Services.Models;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

/// <summary>The hiring manager's thumbs up or down, recorded as a candidate note (MOBILE-APP-PLAN.md section 5.3).</summary>
public class RecruiterReviewServiceTests : RecruiterMobileTestBase
{
    [Fact]
    public async Task Review_WritesAStructuredNote_ThatShowsOnTheCandidateTimeline_WithoutEditCandidates()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions();                       // a hiring manager: no tenant-wide permission at all
        Grant(me, world.JobId, JobRoleConstants.HiringManager);
        var ticket = SeedTicketAt(world, Now.AddDays(-1));

        var up = await BuildReview().Review(ticket, new MobileReviewTicketModel { Decision = ReviewDecisionConstants.ThumbsUp });
        var down = await BuildReview().Review(ticket, new MobileReviewTicketModel { Decision = ReviewDecisionConstants.ThumbsDown, Comment = " Not enough ICU time " });

        Assert.Equal("Hiring manager review: thumbs up", up.Body);
        Assert.Equal("Hiring manager review: thumbs down. Not enough ICU time", down.Body);
        using var context = OpenTenantContext();
        Assert.Equal(2, context.CandidateNote.Count(x => x.CandidateId == world.CandidateId && x.AuthorUserId == me && x.Kind == CandidateNoteKindConstants.Note));
    }

    [Fact]
    public async Task Review_ByAnyoneButTheJobsHiringManager_Is403()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates);
        Grant(me, world.JobId, JobRoleConstants.Interviewer);
        var ticket = SeedTicketAt(world, Now.AddDays(-1));

        var error = await Assert.ThrowsAsync<CodedForbiddenException>(() => BuildReview().Review(ticket, new MobileReviewTicketModel { Decision = ReviewDecisionConstants.ThumbsUp }));

        Assert.Equal("not_hiring_manager", error.Code);
    }

    [Fact]
    public async Task Review_UnknownTicket_Is404_AndATooLongCommentIs422()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions();
        Grant(me, world.JobId, JobRoleConstants.HiringManager);
        var ticket = SeedTicketAt(world, Now.AddDays(-1));

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildReview().Review(Guid.NewGuid(), new MobileReviewTicketModel { Decision = ReviewDecisionConstants.ThumbsUp }));
        await Assert.ThrowsAsync<RequestValidationException>(
            () => BuildReview().Review(ticket, new MobileReviewTicketModel { Decision = ReviewDecisionConstants.ThumbsUp, Comment = new string('x', 1001) }));
    }
}
