using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Utilities;

/// <summary>Builds <see cref="RecruiterTicketCardModel"/>s: the candidate, job and stage are joined in the projection, so any number of cards is one query.
/// <see cref="Finish"/> then fills the fields that depend on the clock (days in stage, stalled), with the same rules as the board and the stalled digest.</summary>
internal static class RecruiterTicketCards
{
    public static IQueryable<RecruiterTicketCardModel> Project(IQueryable<TenantEntity.Ticket> tickets)
        => tickets.Select(x => new RecruiterTicketCardModel
        {
            TicketId = x.Id,
            CandidateId = x.CandidateId,
            CandidateName = x.Candidate!.FirstName + " " + x.Candidate.LastName,
            JobId = x.JobId,
            JobTitle = x.Job!.Title,
            StageId = x.CurrentStageId,
            StageName = x.CurrentStage!.Name,
            StageKind = x.CurrentStage.Kind,
            StageEnteredAt = x.CurrentStageEnteredAt,
            TargetDays = x.CurrentStage.TargetDays,
            BlockedReason = x.BlockedReason,
            AssignedToUserId = x.AssignedToUserId,
            Source = x.Source,
            AppliedAt = x.CreatedTimestamp,
        });

    public static List<RecruiterTicketCardModel> Finish(List<RecruiterTicketCardModel> cards, DateTime nowUtc)
    {
        foreach (var card in cards)
        {
            card.DaysInStage = BoardStageTime.WholeDays(card.StageEnteredAt, nowUtc);
            card.IsStalled = BoardStageTime.IsStalled(card.StageKind, card.TargetDays, BoardStageTime.Days(card.StageEnteredAt, nowUtc));
        }

        return cards;
    }
}
