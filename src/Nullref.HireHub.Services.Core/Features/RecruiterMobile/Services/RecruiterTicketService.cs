using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Features.Workflow.Models;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;

public interface IRecruiterTicketService
{
    /// <summary>Moves a ticket to another stage of its job's pipeline (swipe right, "Move to..."). <c>MoveTicketStage</c> is enforced at the controller;
    /// the pipeline's workflow, the transition rules and the Opening gate are the web's own (<see cref="ITicketService.MoveStage"/>), so a refused move is
    /// the same 409 or 422 with the reason. Returns the refreshed card.</summary>
    [CommandMethod]
    Task<RecruiterTicketCardModel> Move(Guid ticketId, MobileMoveTicketModel model);

    /// <summary>Rejects a ticket (swipe left): a move to the job's Rejected stage with a mandatory outcome reason. Returns the refreshed card.</summary>
    [CommandMethod]
    Task<RecruiterTicketCardModel> Reject(Guid ticketId, MobileRejectTicketModel model);

    /// <summary>Every other stage of the ticket's pipeline with whether a move there is available now and, when it is not, why (the "Move to..." sheet and
    /// the blocked-move explanation).</summary>
    [QueryMethod]
    Task<ListItemsModel<AvailableTransitionModel>> GetTransitions(Guid ticketId);
}

/// <summary>
/// The write half of the pipeline on mobile. It adds nothing to the move rules: it checks what the mobile payload can get wrong in a way the web form
/// cannot (a stage of another pipeline, a Rejected target without a reason, a Hired target without the required opening) with a 422 instead of the
/// argument exceptions the web would surface as a 500, then hands over to <see cref="ITicketService.MoveStage"/>, which owns the workflow, the rules,
/// the effects, the history and the notifications. A ticket of a confidential job the caller may not see is a 404, like on the web.
/// </summary>
[ScopedLifetime]
public class RecruiterTicketService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService, ITicketService ticketService)
    : ServiceBase(serviceConfiguration), IRecruiterTicketService
{
    public async Task<RecruiterTicketCardModel> Move(Guid ticketId, MobileMoveTicketModel model)
    {
        model.Validate();
        var (_, stages) = await LoadVisible(ticketId, nameof(Move));

        var target = stages.FirstOrDefault(s => s.Id == model.StageId)
            ?? throw new RequestValidationException(nameof(model.StageId), "The stage does not belong to this job's pipeline.");
        if (target.Kind == StageKindConstants.Rejected)
            throw new RequestValidationException(nameof(model.StageId), "Use the reject action to reject a candidate: it needs an outcome reason.");

        if (target.Kind == StageKindConstants.Hired && model.OpeningId == null)
        {
            var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
            if (company?.RequireOpeningsForHires == true)
                throw new RequestValidationException(nameof(model.OpeningId), "This agency requires an opening to complete a hire.");
        }

        await ticketService.MoveStage(ticketId, new MoveTicketStageModel { StageId = target.Id, Note = Trimmed(model.Note), OpeningId = model.OpeningId });
        return await LoadCard(ticketId);
    }

    public async Task<RecruiterTicketCardModel> Reject(Guid ticketId, MobileRejectTicketModel model)
    {
        model.Validate();
        var (_, stages) = await LoadVisible(ticketId, nameof(Reject));

        var reason = await TenantContext.OutcomeReason.AsNoTracking().FirstOrDefaultAsync(r => r.Id == model.OutcomeReasonId);
        if (reason == null || reason.StageKind != StageKindConstants.Rejected)
            throw new RequestValidationException(nameof(model.OutcomeReasonId), "The outcome reason does not exist or is not a rejection reason.");

        var rejected = stages.Where(s => s.Kind == StageKindConstants.Rejected).OrderBy(s => s.Ordinal).FirstOrDefault()
            ?? throw new RequestValidationException(nameof(model.OutcomeReasonId), "This job's pipeline has no Rejected stage.");

        await ticketService.MoveStage(ticketId, new MoveTicketStageModel { StageId = rejected.Id, Note = Trimmed(model.Note), OutcomeReasonId = reason.Id });
        return await LoadCard(ticketId);
    }

    public async Task<ListItemsModel<AvailableTransitionModel>> GetTransitions(Guid ticketId)
    {
        await LoadVisible(ticketId, nameof(GetTransitions));
        return await ticketService.GetAvailableTransitions(ticketId);
    }

    /// <summary>The ticket's pipeline stages, or a 404 for an unknown ticket and for one on a confidential job the caller cannot see.</summary>
    private async Task<(Guid JobId, List<TenantDataContext.Entity.PipelineStage> Stages)> LoadVisible(Guid ticketId, string operation)
    {
        var ticket = await TenantContext.Ticket.AsNoTracking()
            .Where(t => t.Id == ticketId)
            .Select(t => new { t.JobId, t.Job!.PipelineId, t.Job.IsConfidential })
            .FirstOrDefaultAsync();
        ticket.ThrowIfNotFound(operation);

        if (ticket!.IsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(UserContextService.UserId, ticket.JobId))
            throw new EntityNotFoundException(operation);

        var stages = await TenantContext.PipelineStage.AsNoTracking()
            .Where(s => s.PipelineId == ticket.PipelineId)
            .OrderBy(s => s.Ordinal)
            .ToListAsync();
        return (ticket.JobId, stages);
    }

    private async Task<RecruiterTicketCardModel> LoadCard(Guid ticketId)
    {
        var card = await RecruiterTicketCards.Project(TenantContext.Ticket.AsNoTracking().Where(t => t.Id == ticketId)).FirstAsync();
        return RecruiterTicketCards.Finish([card], DateTime.UtcNow)[0];
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
