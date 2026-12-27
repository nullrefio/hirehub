using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.Scorecard.Models;
using Nullref.HireHub.Services.Core.Features.Scorecard.Services;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;

public interface IRecruiterScorecardService
{
    /// <summary>The scorecard form of an interview I sat on, with my own submission when there is one. 403 (<c>not_interview_panel_participant</c>) when I am not on
    /// the panel, 404 when the panel does not exist or has no interview kit (a recruiter has to set the kit up on the web first).</summary>
    [QueryMethod]
    Task<RecruiterScorecardFormModel> Get(Guid interviewPanelId);

    /// <summary>Saves my draft (the autosave): <see cref="IScorecardSubmissionService.CreateOrUpdateMine"/>. 409 once submitted.</summary>
    [CommandMethod]
    Task<ScorecardSubmissionModel> Save(Guid interviewPanelId, SaveScorecardSubmissionModel model);

    /// <summary>Submits my draft (<see cref="IScorecardSubmissionService.SubmitMine"/>): 404 without a draft, 409 when already submitted, 422 without an
    /// overall recommendation.</summary>
    [CommandMethod]
    Task<ScorecardSubmissionModel> Submit(Guid interviewPanelId);
}

/// <summary>
/// The scorecard of the recruiter app (MOBILE-APP-PLAN.md section 5.2). The web keys a scorecard by interview kit and makes the client assemble the form from
/// four calls (job scorecard, kit, panel, own submission); this slice answers the whole form in one and keys everything by the interview panel the Interviews
/// list and the Today card already carry. The rules (only a panel participant, only attributes and questions of the kit, a draft until submitted, a
/// recommendation before submitting) are <see cref="IScorecardSubmissionService"/>'s, the web's; this service turns the exceptions the web lets through as
/// a 500 into coded 409 and 422 answers. <c>SubmitScorecard</c> is enforced at the controller.
/// </summary>
[ScopedLifetime]
public class RecruiterScorecardService(IServiceConfiguration serviceConfiguration, IScorecardSubmissionService submissionService)
    : ServiceBase(serviceConfiguration), IRecruiterScorecardService
{
    public async Task<RecruiterScorecardFormModel> Get(Guid interviewPanelId)
    {
        var userId = UserContextService.UserId;
        var panel = await TenantContext.InterviewPanel.AsNoTracking()
            .Where(p => p.Id == interviewPanelId)
            .Select(p => new
            {
                p.Id, p.TicketId, p.ScheduledStart, p.ScheduledEnd, p.Ticket!.CandidateId, CandidateFirst = p.Ticket.Candidate!.FirstName, CandidateLast = p.Ticket.Candidate.LastName,
                p.Ticket.JobId, JobTitle = p.Ticket.Job!.Title,
            })
            .FirstOrDefaultAsync();
        panel.ThrowIfNotFound(nameof(Get));

        RequireParticipant(await IsParticipant(interviewPanelId, userId));

        var kit = await TenantContext.InterviewKit.AsNoTracking()
            .Include(k => k.FocusAttributes)
            .Include(k => k.CustomQuestions)
            .FirstOrDefaultAsync(k => k.InterviewPanelId == interviewPanelId)
            ?? throw new CodedNotFoundException("no_interview_kit", "This interview has no scorecard yet. Ask a recruiter to set it up.");

        var scorecard = await TenantContext.Scorecard.AsNoTracking()
            .Include(s => s.Categories).ThenInclude(c => c.Attributes)
            .FirstOrDefaultAsync(s => s.JobId == panel!.JobId);

        var focus = kit.FocusAttributes.Select(f => f.ScorecardAttributeId).ToHashSet();
        var mine = await TenantContext.ScorecardSubmission.AsNoTracking()
            .Include(s => s.Ratings).Include(s => s.Answers)
            .FirstOrDefaultAsync(s => s.InterviewKitId == kit.Id && s.InterviewerUserId == userId);

        return new RecruiterScorecardFormModel
        {
            InterviewPanelId = interviewPanelId,
            InterviewKitId = kit.Id,
            KitName = kit.Name,
            TicketId = panel!.TicketId,
            CandidateId = panel.CandidateId,
            CandidateName = $"{panel.CandidateFirst} {panel.CandidateLast}".Trim(),
            JobTitle = panel.JobTitle,
            ScheduledStart = DateTime.SpecifyKind(panel.ScheduledStart, DateTimeKind.Utc),
            ScheduledEnd = DateTime.SpecifyKind(panel.ScheduledEnd, DateTimeKind.Utc),
            Categories = (scorecard?.Categories ?? [])
                .OrderBy(c => c.DisplayOrder)
                .Select(c => new ScorecardFormCategoryModel
                {
                    Id = c.Id,
                    Name = c.Name,
                    Attributes = c.Attributes.OrderBy(a => a.DisplayOrder).Select(a => new ScorecardFormAttributeModel { Id = a.Id, Name = a.Name, IsFocus = focus.Contains(a.Id) }).ToList(),
                })
                .ToList(),
            Questions = kit.CustomQuestions.Select(q => new ScorecardFormQuestionModel { Id = q.Id, Text = q.Text, ScorecardAttributeId = q.ScorecardAttributeId }).ToList(),
            Submission = mine == null ? null : Scorecard.Utilities.Extensions.ToModel(mine),
        };
    }

    public async Task<ScorecardSubmissionModel> Save(Guid interviewPanelId, SaveScorecardSubmissionModel model)
    {
        model.Validate();
        var kitId = await LoadKitId(interviewPanelId, nameof(Save));

        var status = await MyStatus(kitId);
        if (status == ScorecardSubmissionStatusConstants.Submitted)
            throw new ConflictException("scorecard_already_submitted", "You already submitted this scorecard, so it can no longer be changed.");

        return await submissionService.CreateOrUpdateMine(kitId, model);
    }

    public async Task<ScorecardSubmissionModel> Submit(Guid interviewPanelId)
    {
        var kitId = await LoadKitId(interviewPanelId, nameof(Submit));

        var mine = await TenantContext.ScorecardSubmission.AsNoTracking()
            .FirstOrDefaultAsync(s => s.InterviewKitId == kitId && s.InterviewerUserId == UserContextService.UserId)
            ?? throw new CodedNotFoundException("no_scorecard_draft", "There is nothing to submit yet: save the scorecard first.");
        if (mine.Status == ScorecardSubmissionStatusConstants.Submitted)
            throw new ConflictException("scorecard_already_submitted", "You already submitted this scorecard.");
        if (mine.OverallRecommendation == null)
            throw new RequestValidationException(nameof(SaveScorecardSubmissionModel.OverallRecommendation), "Choose an overall recommendation before submitting.");

        return await submissionService.SubmitMine(kitId);
    }

    private async Task<Guid> LoadKitId(Guid interviewPanelId, string operation)
    {
        var exists = await TenantContext.InterviewPanel.AsNoTracking().AnyAsync(p => p.Id == interviewPanelId);
        if (!exists)
            throw new EntityNotFoundException(operation);

        RequireParticipant(await IsParticipant(interviewPanelId, UserContextService.UserId));

        var kitId = await TenantContext.InterviewKit.AsNoTracking().Where(k => k.InterviewPanelId == interviewPanelId).Select(k => (Guid?)k.Id).FirstOrDefaultAsync();
        return kitId ?? throw new CodedNotFoundException("no_interview_kit", "This interview has no scorecard yet. Ask a recruiter to set it up.");
    }

    private Task<bool> IsParticipant(Guid interviewPanelId, Guid userId)
        => TenantContext.InterviewPanelParticipant.AsNoTracking().AnyAsync(x => x.InterviewPanelId == interviewPanelId && x.UserId == userId);

    private static void RequireParticipant(bool isParticipant)
    {
        if (!isParticipant)
            throw new CodedForbiddenException("not_interview_panel_participant",
                "You are not on this interview panel, so you cannot fill in a scorecard for it. Ask a recruiter to add you to the panel first.");
    }

    private async Task<ScorecardSubmissionStatusConstants?> MyStatus(Guid kitId)
        => await TenantContext.ScorecardSubmission.AsNoTracking()
            .Where(s => s.InterviewKitId == kitId && s.InterviewerUserId == UserContextService.UserId)
            .Select(s => (ScorecardSubmissionStatusConstants?)s.Status)
            .FirstOrDefaultAsync();
}
