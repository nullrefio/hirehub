using Nullref.HireHub.Services.Core.Filtering;
using Nullref.HireHub.Services.Core.Features.SavedView.Models;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.SavedView.Utilities;

/// <summary>
/// Applying a SavedView to a Ticket queryable, in ONE place (Chunk 52e). TicketService.List (the paged list), TicketService.ListBoard and
/// BoardSignalsService.ListSignals all go through here, so the board and its card signals can never disagree about which tickets a view keeps.
///
/// The rule (TIER0-CHUNK5-SPEC.md 8): a view is usable by its owner and, when its ShareScope is Tenant, by everyone; anything else (unknown id, or
/// someone else's private view) is a KeyNotFoundException, which the API maps to 404 - the same "not found" shape a confidential job uses, never a
/// 403 that would confirm the view exists. The filter is ANDed onto whatever the caller already narrowed (visibility first), so it never widens access.
/// </summary>
public static class SavedViewTicketFilter
{
    /// <summary>The view's filter tree. One query. Throws KeyNotFoundException when the view does not exist or the caller may not use it.</summary>
    public static async Task<FilterNodeModel> ResolveFilter(TenantDataContextType context, Guid userId, Guid savedViewId)
    {
        var view = await context.SavedView.AsNoTracking().FirstOrDefaultAsync(x => x.Id == savedViewId);
        if (view == null || (view.OwnerUserId != userId && view.ShareScope != SavedViewShareScopeConstants.Tenant))
            throw new KeyNotFoundException($"SavedView {savedViewId} not found or not visible.");
        return view.FilterAst.ToModel();
    }

    /// <summary>Narrows <paramref name="tickets"/> to the ones the saved view keeps; a null <paramref name="savedViewId"/> returns the queryable unchanged
    /// (and runs no query).</summary>
    public static async Task<IQueryable<TenantDataContext.Entity.Ticket>> Apply(
        ITicketFilterEvaluator filterEvaluator,
        TenantDataContextType context,
        Guid userId,
        IQueryable<TenantDataContext.Entity.Ticket> tickets,
        Guid? savedViewId)
    {
        if (savedViewId is not { } id)
            return tickets;

        return await filterEvaluator.Apply(tickets, await ResolveFilter(context, userId, id), context);
    }

    /// <summary>Chunk 57b: narrows <paramref name="tickets"/> to the ones whose job is at a client and / or a facility (a link from the client page: "all of Mercy Health"). It is the same filter a saved view would
    /// hold (<c>ClientId</c> / <c>FacilityId</c> compared for equality) built on the fly and ANDed onto what the caller already narrowed; both null returns the queryable unchanged and runs no query.</summary>
    public static async Task<IQueryable<TenantDataContext.Entity.Ticket>> ApplyScope(
        ITicketFilterEvaluator filterEvaluator,
        TenantDataContextType context,
        IQueryable<TenantDataContext.Entity.Ticket> tickets,
        Guid? clientId,
        Guid? facilityId)
    {
        var clauses = new List<FilterNodeModel>();
        if (clientId is { } client)
            clauses.Add(new FilterNodeModel { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.ClientId, Operator = FilterOperatorConstants.Equals, Value = client.ToString() });
        if (facilityId is { } facility)
            clauses.Add(new FilterNodeModel { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.FacilityId, Operator = FilterOperatorConstants.Equals, Value = facility.ToString() });
        if (clauses.Count == 0)
            return tickets;

        var node = clauses.Count == 1 ? clauses[0] : new FilterNodeModel { NodeType = FilterNodeTypeConstants.And, Clauses = clauses };
        return await filterEvaluator.Apply(tickets, node, context);
    }
}
