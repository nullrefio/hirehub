using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the Ticket feature's services.</summary>
internal static class Extensions
{
    public static TicketModel ToModel(this TenantDataContext.Entity.Ticket item)
    {
        return new TicketModel
        {
            Id = item.Id,
            Title = item.Title,
            CandidateId = item.CandidateId,
            JobId = item.JobId,
            CurrentStageId = item.CurrentStageId,
            CurrentStageEnteredAt = item.CurrentStageEnteredAt,
            AssignedToUserId = item.AssignedToUserId,
            CustomFieldValues = item.CustomFieldValues,
            IntegrityFlagged = item.IntegrityFlagged,
            IntegrityFlagReason = item.IntegrityFlagReason,
            Source = item.Source,
            IntegrationClientId = item.IntegrationClientId,
            BlockedReason = item.BlockedReason,
            BlockedAt = item.BlockedAt,
            BlockedByUserId = item.BlockedByUserId,
            ExternalSubmission = item.ExternalSubmission == null
                ? null
                : new TicketExternalSubmissionModel
                {
                    CoverLetter = item.ExternalSubmission.CoverLetter,
                    SubmittedAt = DateTime.SpecifyKind(item.ExternalSubmission.SubmittedAt, DateTimeKind.Utc),
                    SupplementalAnswers = item.ExternalSubmission.SupplementalAnswers
                        .Select(x => new TicketExternalAnswerModel { Question = x.Question, Answer = x.Answer })
                        .ToList(),
                },
        };
    }
}
