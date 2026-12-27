using Nullref.HireHub.Services.Core.Features.Scorecard.Models;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

/// <summary>
/// The scorecard of one interview as the mobile form needs it, in a single response (<c>GET recruiter/scorecards/{interviewPanelId}</c>): the interview, the
/// job's scorecard attributes by category (the kit's focus attributes flagged), the kit's questions and my own submission (null until the first autosave).
/// The route is keyed by the interview panel, not by a submission id, because a draft does not exist before its first save and every kit belongs to exactly
/// one panel.
/// </summary>
public class RecruiterScorecardFormModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid InterviewPanelId { get; set; }

    [Required]
    public Guid InterviewKitId { get; set; }

    public string? KitName { get; set; }

    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string CandidateName { get; set; } = string.Empty;

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    [Required]
    public DateTime ScheduledStart { get; set; }

    [Required]
    public DateTime ScheduledEnd { get; set; }

    [Required]
    public List<ScorecardFormCategoryModel> Categories { get; set; } = [];

    [Required]
    public List<ScorecardFormQuestionModel> Questions { get; set; } = [];

    /// <summary>My submission (Draft or Submitted); null when I have not saved anything yet.</summary>
    public ScorecardSubmissionModel? Submission { get; set; }
}

public class ScorecardFormCategoryModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public List<ScorecardFormAttributeModel> Attributes { get; set; } = [];
}

public class ScorecardFormAttributeModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>True when the interview's kit asks me to focus on this attribute (the others are "other attributes").</summary>
    [Required]
    public bool IsFocus { get; set; }
}

public class ScorecardFormQuestionModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string Text { get; set; } = string.Empty;

    public Guid? ScorecardAttributeId { get; set; }
}

public enum ReviewDecisionConstants
{
    ThumbsUp = 0,
    ThumbsDown = 1,
}

/// <summary>The body of <c>POST recruiter/tickets/{ticketId}/review</c>: the hiring manager's thumbs up or down on a candidate, with an optional comment.</summary>
public class MobileReviewTicketModel : AbstractValidatableModel, IModel
{
    public const int MaxCommentLength = 1000;

    [Required]
    public ReviewDecisionConstants Decision { get; set; }

    public string? Comment { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (Comment != null && Comment.Trim().Length > MaxCommentLength)
            yield return new ValidationResult($"Comment must be {MaxCommentLength} characters or fewer.", [nameof(Comment)]);
    }
}
