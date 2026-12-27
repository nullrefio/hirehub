using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.RecruiterTarget.Utilities;

/// <summary>
/// The one read of target rows behind My Desk and the Team tab (Chunk 62b). Static over the tenant context, like <c>SpreadQueries</c>, so no service needs a new constructor parameter. Rows that start after
/// <c>upTo</c> are not needed and not read. Spread rows (money) are read only when the caller may see rates: leaving them out here is the guard, so no caller of the book can show a spread target by mistake.
/// </summary>
public static class RecruiterTargetQueries
{
    public static async Task<RecruiterTargetRules.TargetBook> Load(TenantDataContextType context, DateOnly upTo, bool includeSpread, IReadOnlyCollection<Guid>? users = null)
    {
        var query = context.RecruiterTarget.AsNoTracking().Where(x => x.EffectiveFrom <= upTo);
        if (!includeSpread)
            query = query.Where(x => x.Metric != RecruiterTargetMetricConstants.Spread);
        if (users != null)
            query = query.Where(x => x.UserId == null || users.Contains(x.UserId.Value));

        var rows = await query.Select(x => new TargetRow(x.UserId, x.Metric, x.PerWeek, x.EffectiveFrom)).ToListAsync();
        return new RecruiterTargetRules.TargetBook(rows);
    }
}
