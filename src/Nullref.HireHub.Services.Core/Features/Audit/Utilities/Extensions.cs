using Nullref.HireHub.Services.Core.Features.Audit.Models;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Audit.Utilities;

internal static class Extensions
{
    public static AuditEntryModel ToModel(this AuditEntry item)
    {
        return new AuditEntryModel
        {
            Id = item.Id,
            SequenceNumber = item.SequenceNumber,
            ActorUserId = item.ActorUserId,
            ActorApiTokenId = item.ActorApiTokenId,
            ActorIntegrationClientId = item.ActorIntegrationClientId,
            SubjectType = item.SubjectType,
            SubjectId = item.SubjectId,
            Action = item.Action,
            DataClass = item.DataClass,
            PurposeCode = item.PurposeCode,
            OccurredAt = item.OccurredAt,
            RequestId = item.RequestId,
            IpAddress = item.IpAddress,
            Result = item.Result,
        };
    }
}
