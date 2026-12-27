using Nullref.HireHub.Services.Core.Features.Scorecard.Models;

namespace Nullref.HireHub.Services.Core.Features.Scorecard.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the Scorecard feature's
/// services.</summary>
public static class Extensions
{
    public static ScorecardModel ToModel(this TenantDataContext.Entity.Scorecard entity) => new()
    {
        Id = entity.Id,
        JobId = entity.JobId,
        Name = entity.Name,
        Categories = entity.Categories
            .OrderBy(x => x.DisplayOrder)
            .Select(x => x.ToModel())
            .ToList(),
    };

    public static ScorecardCategoryModel ToModel(this TenantDataContext.Entity.ScorecardCategory entity) => new()
    {
        Id = entity.Id,
        ScorecardId = entity.ScorecardId,
        Name = entity.Name,
        DisplayOrder = entity.DisplayOrder,
        Attributes = entity.Attributes
            .OrderBy(x => x.DisplayOrder)
            .Select(x => x.ToModel())
            .ToList(),
    };

    public static ScorecardAttributeModel ToModel(this TenantDataContext.Entity.ScorecardAttribute entity) => new()
    {
        Id = entity.Id,
        ScorecardCategoryId = entity.ScorecardCategoryId,
        Name = entity.Name,
        DisplayOrder = entity.DisplayOrder,
    };

    public static InterviewKitModel ToModel(this TenantDataContext.Entity.InterviewKit entity) => new()
    {
        Id = entity.Id,
        InterviewPanelId = entity.InterviewPanelId,
        Name = entity.Name,
        FocusAttributeIds = entity.FocusAttributes.Select(x => x.ScorecardAttributeId).ToList(),
        CustomQuestions = entity.CustomQuestions.Select(x => x.ToModel()).ToList(),
    };

    public static CustomQuestionModel ToModel(this TenantDataContext.Entity.CustomQuestion entity) => new()
    {
        Id = entity.Id,
        InterviewKitId = entity.InterviewKitId,
        Text = entity.Text,
        ScorecardAttributeId = entity.ScorecardAttributeId,
    };

    public static ScorecardSubmissionModel ToModel(this TenantDataContext.Entity.ScorecardSubmission entity) => new()
    {
        Id = entity.Id,
        InterviewKitId = entity.InterviewKitId,
        InterviewerUserId = entity.InterviewerUserId,
        Status = entity.Status,
        OverallRecommendation = entity.OverallRecommendation,
        GeneralNotes = entity.GeneralNotes,
        SubmittedAt = entity.SubmittedAt,
        Ratings = entity.Ratings.Select(x => x.ToModel()).ToList(),
        Answers = entity.Answers.Select(x => x.ToModel()).ToList(),
    };

    public static ScorecardSubmissionRatingModel ToModel(this TenantDataContext.Entity.ScorecardSubmissionRating entity) => new()
    {
        ScorecardAttributeId = entity.ScorecardAttributeId,
        Rating = entity.Rating,
    };

    public static ScorecardSubmissionAnswerModel ToModel(this TenantDataContext.Entity.ScorecardSubmissionAnswer entity) => new()
    {
        CustomQuestionId = entity.CustomQuestionId,
        AnswerText = entity.AnswerText,
    };
}
