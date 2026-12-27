using Nullref.HireHub.Services.Models;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.Scorecard.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

/// <summary>The mobile scorecard: the one-call form, the autosaved draft and the submission, keyed by the interview panel (MOBILE-APP-PLAN.md section 5.2).</summary>
public class RecruiterScorecardServiceTests : RecruiterMobileTestBase
{
    private (Guid Me, Interview Interview, List<Guid> Attributes, Guid QuestionId) Setup()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(PermissionConstants.SubmitScorecard);
        var attributes = SeedJobScorecard(world.JobId);
        var ticket = SeedTicketAt(world, Now.AddDays(-3));
        var interview = SeedPanel(ticket, Now.AddDays(-1), [me]);
        var question = SeedKitFocusAndQuestion(interview.KitId!.Value, attributes[1]);
        return (me, interview, attributes, question);
    }

    [Fact]
    public async Task Get_ReturnsTheWholeForm_WithFocusAttributesFlagged_AndNoSubmissionBeforeTheFirstSave()
    {
        var (_, interview, attributes, questionId) = Setup();

        var form = await BuildScorecards().Get(interview.PanelId);

        Assert.Equal(interview.PanelId, form.InterviewPanelId);
        Assert.Equal(interview.KitId, form.InterviewKitId);
        Assert.Equal("Ada Lovelace", form.CandidateName);
        Assert.Equal("Staff Nurse", form.JobTitle);
        Assert.Equal(["Skills", "Culture"], form.Categories.Select(x => x.Name));
        Assert.Equal(["Triage", "Charting"], form.Categories[0].Attributes.Select(x => x.Name));
        Assert.Equal([false, true], form.Categories[0].Attributes.Select(x => x.IsFocus));
        Assert.Equal(attributes[2], form.Categories[1].Attributes[0].Id);
        var question = Assert.Single(form.Questions);
        Assert.Equal(questionId, question.Id);
        Assert.Null(form.Submission);
    }

    [Fact]
    public async Task Get_AfterASave_CarriesMyDraft()
    {
        var (_, interview, attributes, _) = Setup();
        await BuildScorecards().Save(interview.PanelId, new SaveScorecardSubmissionModel
        {
            OverallRecommendation = ScorecardRatingConstants.Yes, GeneralNotes = "Calm under pressure",
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributes[0], Rating = ScorecardRatingConstants.StrongYes }],
        });

        var form = await BuildScorecards().Get(interview.PanelId);

        Assert.NotNull(form.Submission);
        Assert.Equal(ScorecardSubmissionStatusConstants.Draft, form.Submission!.Status);
        Assert.Equal("Calm under pressure", form.Submission.GeneralNotes);
        Assert.Equal(ScorecardRatingConstants.StrongYes, Assert.Single(form.Submission.Ratings).Rating);
    }

    [Fact]
    public async Task Get_WhenIAmNotOnThePanel_Is403_ForAnUnknownPanel404_AndWithoutAKit404()
    {
        var (_, interview, _, _) = Setup();
        var stranger = SignInAsUserWithPermissions(PermissionConstants.SubmitScorecard);
        var world = SeedWorld(jobTitle: "Other");
        var noKit = SeedPanel(SeedTicketAt(world, Now.AddDays(-3)), Now.AddDays(-1), [stranger], withKit: false);

        var forbidden = await Assert.ThrowsAsync<CodedForbiddenException>(() => BuildScorecards().Get(interview.PanelId));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildScorecards().Get(Guid.NewGuid()));
        var missing = await Assert.ThrowsAsync<CodedNotFoundException>(() => BuildScorecards().Get(noKit.PanelId));

        Assert.Equal("not_interview_panel_participant", forbidden.Code);
        Assert.Equal("no_interview_kit", missing.Code);
    }

    [Fact]
    public async Task Save_IsAnUpsertOfTheDraft_ReplacingRatingsAndAnswers()
    {
        var (me, interview, attributes, questionId) = Setup();

        var first = await BuildScorecards().Save(interview.PanelId, new SaveScorecardSubmissionModel
        {
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributes[0], Rating = ScorecardRatingConstants.No }],
        });
        var second = await BuildScorecards().Save(interview.PanelId, new SaveScorecardSubmissionModel
        {
            OverallRecommendation = ScorecardRatingConstants.Yes,
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributes[2], Rating = ScorecardRatingConstants.Yes }],
            Answers = [new ScorecardSubmissionAnswerModel { CustomQuestionId = questionId, AnswerText = "Led the response" }],
        });

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(attributes[2], Assert.Single(second.Ratings).ScorecardAttributeId);
        Assert.Equal("Led the response", Assert.Single(second.Answers).AnswerText);
        using var context = OpenTenantContext();
        Assert.Equal(1, context.ScorecardSubmission.Count(x => x.InterviewerUserId == me));
    }

    [Fact]
    public async Task Save_ForAnotherPanel_Is403_AndAfterSubmitting_409()
    {
        var (_, interview, _, _) = Setup();
        await BuildScorecards().Save(interview.PanelId, new SaveScorecardSubmissionModel { OverallRecommendation = ScorecardRatingConstants.Yes });
        await BuildScorecards().Submit(interview.PanelId);

        var locked = await Assert.ThrowsAsync<ConflictException>(() => BuildScorecards().Save(interview.PanelId, new SaveScorecardSubmissionModel()));
        Assert.Equal("scorecard_already_submitted", locked.Code);

        SignInAsUserWithPermissions(PermissionConstants.SubmitScorecard);
        await Assert.ThrowsAsync<CodedForbiddenException>(() => BuildScorecards().Save(interview.PanelId, new SaveScorecardSubmissionModel()));
    }

    [Fact]
    public async Task Submit_NeedsASavedDraft_ARecommendation_AndWorksOnce()
    {
        var (_, interview, _, _) = Setup();

        var none = await Assert.ThrowsAsync<CodedNotFoundException>(() => BuildScorecards().Submit(interview.PanelId));
        await BuildScorecards().Save(interview.PanelId, new SaveScorecardSubmissionModel { GeneralNotes = "thin" });
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildScorecards().Submit(interview.PanelId));
        await BuildScorecards().Save(interview.PanelId, new SaveScorecardSubmissionModel { OverallRecommendation = ScorecardRatingConstants.StrongNo });

        var submitted = await BuildScorecards().Submit(interview.PanelId);
        var again = await Assert.ThrowsAsync<ConflictException>(() => BuildScorecards().Submit(interview.PanelId));

        Assert.Equal("no_scorecard_draft", none.Code);
        Assert.Equal(ScorecardSubmissionStatusConstants.Submitted, submitted.Status);
        Assert.NotNull(submitted.SubmittedAt);
        Assert.Equal("scorecard_already_submitted", again.Code);
    }

    [Fact]
    public async Task Submit_TakesTheInterviewOffTheOwedList()
    {
        var (_, interview, _, _) = Setup();
        Assert.Equal(1, (await BuildToday().GetAt(Now, null)).ScorecardsOwedTotal);

        await BuildScorecards().Save(interview.PanelId, new SaveScorecardSubmissionModel { OverallRecommendation = ScorecardRatingConstants.Yes });
        await BuildScorecards().Submit(interview.PanelId);

        Assert.Equal(0, (await BuildToday().GetAt(Now, null)).ScorecardsOwedTotal);
    }
}
