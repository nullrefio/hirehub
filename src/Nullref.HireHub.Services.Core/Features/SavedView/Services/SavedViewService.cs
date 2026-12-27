using Nullref.HireHub.Services.Core.Features.SavedView.Models;
using Nullref.HireHub.Services.Core.Features.SavedView.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using SavedViewEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity.SavedView;

namespace Nullref.HireHub.Services.Core.Features.SavedView.Services;

/// <summary>
/// TIER0-CHUNK5-SPEC.md §7. Ownership, not a permission, gates Update/Delete (spec §0 Decision
/// 7) — every user may create, list and apply their own SavedViews and any Tenant-shared one;
/// only the owner may rename, edit, delete or reshare their own. A caller who names someone
/// else's view (or a Private view they don't own) gets the same "not found" shape TicketService
/// already uses for a confidential job (TIER0-CHUNK2-SPEC.md) — never a 403 that would confirm
/// the view exists and belongs to someone else.
/// </summary>
public interface ISavedViewService
{
    [QueryMethod]
    Task<ListItemsModel<SavedViewModel>> List(SavedViewSubjectConstants subject);
    [QueryMethod]
    Task<SavedViewModel> Get(Guid id);
    [CommandMethod]
    Task<SavedViewModel> Create(CreateSavedViewModel model);
    [CommandMethod]
    Task<SavedViewModel> Update(Guid id, UpdateSavedViewModel model);
    [CommandMethod]
    Task Delete(Guid id);

    /// <summary>Chunk 59a: stores the pipeline grid's columns and sort on a view the caller owns (anyone else's view, shared or not, is a 404 like Update). Unknown column or sort keys are a coded 422 (<c>grid_columns_invalid</c> / <c>grid_sort_invalid</c>).
    /// An empty column list resets the view to the default columns. Does not touch the filter or the sharing, so it is allowed on a view a colour rule uses.</summary>
    [CommandMethod]
    Task<SavedViewModel> SaveGridState(Guid id, SaveSavedViewGridStateModel model);

    /// <summary>Chunk 60b: pins the view into the Queues page's left rail as a custom queue (or unpins it) on a view the caller owns (anyone else's is a 404, shared or not). At most <see cref="SavedViewService.MaxPinnedQueues"/> views can be pinned per user:
    /// 422 <c>queue_pin_limit</c> beyond that. Does not touch the filter or the sharing, so it is allowed on a view a colour rule uses.</summary>
    [CommandMethod]
    Task<SavedViewModel> SaveQueuePin(Guid id, SaveSavedViewQueuePinModel model);
}

[ScopedLifetime]
public class SavedViewService(IServiceConfiguration serviceConfiguration)
    : ServiceBase(serviceConfiguration), ISavedViewService
{
    /// <summary>The most views one user can pin into the Queues rail (Chunk 60b).</summary>
    public const int MaxPinnedQueues = 10;

    public async Task<ListItemsModel<SavedViewModel>> List(SavedViewSubjectConstants subject)
    {
        var userId = UserContextService.UserId;
        var views = await TenantContext.SavedView.AsNoTracking()
            .Where(x => x.Subject == subject && (x.OwnerUserId == userId || x.ShareScope == SavedViewShareScopeConstants.Tenant))
            .OrderBy(x => x.Name)
            .ToListAsync();
        return new ListItemsModel<SavedViewModel> { Items = views.Select(x => x.ToModel()).ToList() };
    }

    public async Task<SavedViewModel> Get(Guid id)
    {
        var userId = UserContextService.UserId;
        var entity = await TenantContext.SavedView.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && (x.OwnerUserId == userId || x.ShareScope == SavedViewShareScopeConstants.Tenant));
        if (entity == null)
            throw new KeyNotFoundException($"{nameof(Get)}: SavedView {id} not found.");
        return entity.ToModel();
    }

    public async Task<SavedViewModel> Create(CreateSavedViewModel model)
    {
        model.Validate();

        var entity = new SavedViewEntity
        {
            Name = model.Name,
            OwnerUserId = UserContextService.UserId,
            ShareScope = model.ShareScope,
            Subject = model.Subject,
            FilterAst = model.FilterAst.ToEntity(),
        };
        TenantContext.SavedView.Add(entity);
        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task<SavedViewModel> Update(Guid id, UpdateSavedViewModel model)
    {
        model.Validate();

        var entity = await GetOwned(id);

        // Chunk 52d: a company colour rule colours everyone's board by this view's filter, so the view must stay shared with the company.
        if (model.ShareScope != SavedViewShareScopeConstants.Tenant
            && await TenantContext.BoardCardColorRule.AnyAsync(x => x.SavedViewId == id))
        {
            throw new ConflictException("saved_view_in_color_rule",
                "This view colours cards on the company board, so it has to stay shared with the whole company. Remove it from the board colour rules first.");
        }

        entity.Name = model.Name;
        entity.ShareScope = model.ShareScope;
        entity.FilterAst = model.FilterAst.ToEntity();
        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task<SavedViewModel> SaveGridState(Guid id, SaveSavedViewGridStateModel model)
    {
        model.Validate();

        var entity = await GetOwned(id);
        entity.GridColumns = TicketGridColumns.NormalizeColumns(model.Columns);
        entity.GridSort = TicketGridColumns.NormalizeOrder(model.Sort);
        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task<SavedViewModel> SaveQueuePin(Guid id, SaveSavedViewQueuePinModel model)
    {
        model.Validate();

        var entity = await GetOwned(id);
        if (model.Pinned && !entity.QueuePinned
            && await TenantContext.SavedView.CountAsync(x => x.OwnerUserId == entity.OwnerUserId && x.QueuePinned) >= MaxPinnedQueues)
        {
            throw new CodedUnprocessableException("queue_pin_limit", $"You can pin at most {MaxPinnedQueues} views as queues. Unpin one first.");
        }

        entity.QueuePinned = model.Pinned;
        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task Delete(Guid id)
    {
        var entity = await GetOwned(id);

        // Chunk 52d: deleting it would silently remove (or orphan) a colour rule: refuse with a clear message instead. No cascade.
        if (await TenantContext.BoardCardColorRule.AnyAsync(x => x.SavedViewId == id))
        {
            throw new ConflictException("saved_view_in_color_rule",
                "This view is used by a board colour rule. Remove the rule (Admin, Company, Board) before deleting the view.");
        }

        TenantContext.SavedView.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }

    /// <summary>Loads a SavedView the caller owns, or throws the same "not found" shape as a
    /// missing row — see this class's own doc comment on why a mismatch is never a 403.</summary>
    private async Task<SavedViewEntity> GetOwned(Guid id)
    {
        var userId = UserContextService.UserId;
        var entity = await TenantContext.SavedView.FirstOrDefaultAsync(x => x.Id == id);
        if (entity == null || entity.OwnerUserId != userId)
            throw new KeyNotFoundException($"{nameof(GetOwned)}: SavedView {id} not found.");
        return entity;
    }
}
