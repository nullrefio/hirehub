using Nullref.Common.ModelBases.Exceptions;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

/// <summary>Chunk 67a: the check Cancel and EndEarly make on the reason they are given, static over the tenant context so <c>AssignmentService</c> keeps its constructor.</summary>
public static class CancellationReasonLookup
{
    /// <summary>422 <c>reason_not_found</c> for an unknown id, 422 <c>reason_inactive</c> for a retired reason (a retired reason keeps its label on old rows, but cannot be picked again).</summary>
    public static async Task RequireActive(TenantDataContextType context, Guid id)
    {
        var reason = await context.AssignmentCancellationReason.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new { x.IsActive })
            .FirstOrDefaultAsync();
        if (reason == null)
            throw new CodedUnprocessableException("reason_not_found", "That cancellation reason does not exist.");

        if (!reason.IsActive)
            throw new CodedUnprocessableException("reason_inactive", "That cancellation reason has been retired. Pick another one.");
    }
}
