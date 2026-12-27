using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Scorecard.Models;
using Nullref.HireHub.Services.Core.Features.Scorecard.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Scorecard.Services;

public interface IScorecardSubmissionService
{
    /// <summary>TIER0-CHUNK11-SPEC.md §0 Decision 6's visibility gate: the caller's own row is
    /// always included; every other row is included only if the caller's own submission for this
    /// kit is Submitted, or the caller holds ViewScorecards tenant-wide.</summary>
    [QueryMethod]
    Task<ListItemsModel<ScorecardSubmissionModel>> List(Guid interviewKitId);

    /// <summary>The caller's own row, any status. Throws (404-shaped) if they never created
    /// one.</summary>
    [QueryMethod]
    Task<ScorecardSubmissionModel> GetMine(Guid interviewKitId);

    /// <summary>Upsert while the caller's own submission (if any) is still Draft. Validates the
    /// caller is an InterviewPanelParticipant on the kit's panel (Decision 8), and that every
    /// referenced ScorecardAttributeId/CustomQuestionId actually belongs to the kit. Rejects if
    /// the caller's existing submission is already Submitted.</summary>
    [CommandMethod]
    Task<ScorecardSubmissionModel> CreateOrUpdateMine(Guid interviewKitId, SaveScorecardSubmissionModel model);

    /// <summary>Sets Status = Submitted, SubmittedAt = UtcNow. Rejects if OverallRecommendation
    /// is still null — submitting an incomplete form is a client bug worth surfacing.</summary>
    [CommandMethod]
    Task<ScorecardSubmissionModel> SubmitMine(Guid interviewKitId);
}

/// <summary>
/// A participant's own Create/Update/Submit over ScorecardSubmission, plus the Decision 6
/// visibility gate on List (TIER0-CHUNK11-SPEC.md §0 Decisions 6/8, §5/§6) —
/// SubmitScorecard/ViewScorecards-gated at the controller.
/// </summary>
[ScopedLifetime]
public class ScorecardSubmissionService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService)
    : ServiceBase(serviceConfiguration), IScorecardSubmissionService
{
    public async Task<ListItemsModel<ScorecardSubmissionModel>> List(Guid interviewKitId)
    {
        var callerId = UserContextService.UserId;

        var submissions = await TenantContext.ScorecardSubmission
            .Include(x => x.Ratings)
            .Include(x => x.Answers)
            .AsNoTracking()
            .Where(x => x.InterviewKitId == interviewKitId)
            .ToListAsync();

        var own = submissions.FirstOrDefault(x => x.InterviewerUserId == callerId);
        var hasBypass = await jobAuthorizationService.HasTenantWidePermission(callerId, PermissionConstants.ViewScorecards);
        var ownIsSubmitted = own?.Status == ScorecardSubmissionStatusConstants.Submitted;

        if (hasBypass || ownIsSubmitted)
            return new ListItemsModel<ScorecardSubmissionModel> { Items = submissions.Select(x => x.ToModel()).ToList() };

        // Decision 6: a non-privileged caller whose own submission isn't Submitted yet sees only
        // their own row (Draft or none) — every other interviewer's row stays invisible.
        return new ListItemsModel<ScorecardSubmissionModel> { Items = own == null ? [] : [own.ToModel()] };
    }

    public async Task<ScorecardSubmissionModel> GetMine(Guid interviewKitId)
    {
        var entity = await LoadMine(interviewKitId).ThrowIfNotFoundAsync(nameof(GetMine));
        return entity.ToModel();
    }

    public async Task<ScorecardSubmissionModel> CreateOrUpdateMine(Guid interviewKitId, SaveScorecardSubmissionModel model)
    {
        model.Validate();

        var callerId = UserContextService.UserId;

        var kit = await TenantContext.InterviewKit
            .Include(x => x.FocusAttributes)
            .Include(x => x.CustomQuestions)
            .FirstOrDefaultAsync(x => x.Id == interviewKitId)
            .ThrowIfNotFoundAsync(nameof(CreateOrUpdateMine));

        // Decision 8: real validation, not merely a permission check — someone who wasn't on
        // the panel has nothing to submit feedback about.
        var isParticipant = await TenantContext.InterviewPanelParticipant.AsNoTracking()
            .AnyAsync(x => x.InterviewPanelId == kit.InterviewPanelId && x.UserId == callerId);
        if (!isParticipant)
            throw new CodedForbiddenException("not_interview_panel_participant",
                "You are not on this interview panel, so you cannot submit a scorecard for it. Ask a recruiter to add you to the panel first.");

        // Any attribute on the job's scorecard can be rated, not only the kit's focus attributes:
        // the submission form shows the non-focus ones under "Other attributes".
        var jobId = await TenantContext.InterviewPanel.AsNoTracking()
            .Where(x => x.Id == kit.InterviewPanelId)
            .Join(TenantContext.Ticket.AsNoTracking(), panel => panel.TicketId, ticket => ticket.Id, (panel, ticket) => ticket.JobId)
            .FirstOrDefaultAsync();
        var validAttributeIds = await TenantContext.Scorecard.AsNoTracking()
            .Where(x => x.JobId == jobId)
            .SelectMany(x => x.Categories)
            .SelectMany(x => x.Attributes)
            .Select(x => x.Id)
            .ToListAsync();
        validAttributeIds.AddRange(kit.FocusAttributes.Select(x => x.ScorecardAttributeId));
        var validAttributeSet = validAttributeIds.ToHashSet();
        var validQuestionIds = kit.CustomQuestions.Select(x => x.Id).ToHashSet();

        foreach (var rating in model.Ratings)
        {
            if (!validAttributeSet.Contains(rating.ScorecardAttributeId))
                throw new ArgumentException($"{nameof(CreateOrUpdateMine)}: ScorecardAttribute {rating.ScorecardAttributeId} is not an attribute of the job's Scorecard for InterviewKit {interviewKitId}.");
        }

        foreach (var answer in model.Answers)
        {
            if (!validQuestionIds.Contains(answer.CustomQuestionId))
                throw new ArgumentException($"{nameof(CreateOrUpdateMine)}: CustomQuestion {answer.CustomQuestionId} does not belong to InterviewKit {interviewKitId}.");
        }

        var entity = await TenantContext.ScorecardSubmission
            .Include(x => x.Ratings)
            .Include(x => x.Answers)
            .FirstOrDefaultAsync(x => x.InterviewKitId == interviewKitId && x.InterviewerUserId == callerId);

        if (entity != null && entity.Status == ScorecardSubmissionStatusConstants.Submitted)
            throw new InvalidOperationException($"{nameof(CreateOrUpdateMine)}: submission for InterviewKit {interviewKitId} is already Submitted and cannot be edited.");

        if (entity == null)
        {
            entity = new TenantEntity.ScorecardSubmission
            {
                InterviewKitId = interviewKitId,
                InterviewerUserId = callerId,
                Status = ScorecardSubmissionStatusConstants.Draft,
            };
            TenantContext.ScorecardSubmission.Add(entity);
        }

        entity.OverallRecommendation = model.OverallRecommendation;
        entity.GeneralNotes = model.GeneralNotes;

        foreach (var rating in entity.Ratings.ToList())
            TenantContext.ScorecardSubmissionRating.Remove(rating);
        entity.Ratings.Clear();

        foreach (var rating in model.Ratings)
            entity.Ratings.Add(new TenantEntity.ScorecardSubmissionRating { ScorecardAttributeId = rating.ScorecardAttributeId, Rating = rating.Rating });

        foreach (var answer in entity.Answers.ToList())
            TenantContext.ScorecardSubmissionAnswer.Remove(answer);
        entity.Answers.Clear();

        foreach (var answer in model.Answers)
            entity.Answers.Add(new TenantEntity.ScorecardSubmissionAnswer { CustomQuestionId = answer.CustomQuestionId, AnswerText = answer.AnswerText });

        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<ScorecardSubmissionModel> SubmitMine(Guid interviewKitId)
    {
        var entity = await LoadMine(interviewKitId).ThrowIfNotFoundAsync(nameof(SubmitMine));

        if (entity.Status == ScorecardSubmissionStatusConstants.Submitted)
            throw new InvalidOperationException($"{nameof(SubmitMine)}: submission for InterviewKit {interviewKitId} is already Submitted.");

        if (entity.OverallRecommendation == null)
            throw new InvalidOperationException($"{nameof(SubmitMine)}: OverallRecommendation must be set before submitting.");

        entity.Status = ScorecardSubmissionStatusConstants.Submitted;
        entity.SubmittedAt = DateTime.UtcNow;
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    private async Task<TenantEntity.ScorecardSubmission?> LoadMine(Guid interviewKitId)
    {
        var callerId = UserContextService.UserId;
        return await TenantContext.ScorecardSubmission
            .Include(x => x.Ratings)
            .Include(x => x.Answers)
            .FirstOrDefaultAsync(x => x.InterviewKitId == interviewKitId && x.InterviewerUserId == callerId);
    }
}
