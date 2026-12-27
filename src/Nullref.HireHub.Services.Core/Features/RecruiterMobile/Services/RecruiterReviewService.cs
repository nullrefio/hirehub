using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;

public interface IRecruiterReviewService
{
    /// <summary>The hiring manager's thumbs up or down on a candidate who waits for review. Only a user who holds the HiringManager role on the ticket's job may
    /// decide (403 <c>not_hiring_manager</c> otherwise); a ticket of a job the caller cannot see is a 404.</summary>
    [CommandMethod]
    Task<RecruiterNoteModel> Review(Guid ticketId, MobileReviewTicketModel model);
}

/// <summary>
/// The "thumbs up or down" of hiring-manager mode (MOBILE-APP-PLAN.md section 5.3). HireHub has no candidate-review or feedback entity outside the interview
/// scorecard (which needs a scheduled interview and a kit), so the least invasive mechanism is the one the web already shows to the whole hiring team: a
/// <c>CandidateNote</c>. The decision is written as a note ("Hiring manager review: thumbs up", plus the comment) through the same
/// <see cref="IRecruiterCandidateService.AddNote"/> the Notes box uses, so it appears on the candidate's timeline for the recruiter, in the web too, with no
/// new table and no migration. The route is gated by <c>ViewCandidates</c> on the ticket, not <c>EditCandidates</c>, because hiring managers usually cannot
/// edit candidates; the HiringManager role check below is what makes this write safe.
/// </summary>
[ScopedLifetime]
public class RecruiterReviewService(IServiceConfiguration serviceConfiguration, IRecruiterCandidateService candidateService)
    : ServiceBase(serviceConfiguration), IRecruiterReviewService
{
    public const string NotePrefix = "Hiring manager review: ";

    public async Task<RecruiterNoteModel> Review(Guid ticketId, MobileReviewTicketModel model)
    {
        model.Validate();

        var ticket = await TenantContext.Ticket.AsNoTracking().Where(t => t.Id == ticketId).Select(t => new { t.CandidateId, t.JobId }).FirstOrDefaultAsync();
        ticket.ThrowIfNotFound(nameof(Review));

        var isHiringManager = await TenantContext.JobRoleActor.AsNoTracking()
            .AnyAsync(a => a.JobId == ticket!.JobId && a.UserId == UserContextService.UserId && a.JobRole == JobRoleConstants.HiringManager);
        if (!isHiringManager)
            throw new CodedForbiddenException("not_hiring_manager", "Only the hiring manager of this job can give a thumbs up or down on its candidates.");

        var verdict = model.Decision == ReviewDecisionConstants.ThumbsUp ? "thumbs up" : "thumbs down";
        var comment = string.IsNullOrWhiteSpace(model.Comment) ? null : model.Comment.Trim();
        var body = comment == null ? $"{NotePrefix}{verdict}" : $"{NotePrefix}{verdict}. {comment}";

        return await candidateService.AddNote(ticket!.CandidateId, new MobileAddNoteModel { Body = body });
    }
}
