using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Models;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;
using BoardCardColorRuleEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity.BoardCardColorRule;

namespace Nullref.HireHub.Services.Core.Features.BoardSignals.Services;

public interface IBoardColorRuleService
{
    /// <summary>The company's colour rules in evaluation order.</summary>
    [QueryMethod]
    Task<ListItemsModel<BoardColorRuleModel>> List();

    /// <summary>The company's default colour mode, pill layout and colour rules: what any board viewer needs to colour and lay out cards.</summary>
    [QueryMethod]
    Task<BoardColorSettingsModel> GetSettings();

    /// <summary>Adds a rule at the end of the order. At most 10 rules; the saved view must be shared with the whole company.</summary>
    [CommandMethod]
    Task<BoardColorRuleModel> Create(SaveBoardColorRuleModel model);

    [CommandMethod]
    Task<BoardColorRuleModel> Update(Guid id, SaveBoardColorRuleModel model);

    [CommandMethod]
    Task Delete(Guid id);

    /// <summary>Sets the evaluation order: every rule id exactly once, first = highest priority.</summary>
    [CommandMethod]
    Task<ListItemsModel<BoardColorRuleModel>> Reorder(ReorderBoardColorRulesModel model);
}

/// <summary>
/// The company's board colour rules (Chunk 52d): "cards matching this saved view get this colour", tried in order, first match wins.
/// Managing them is a company-settings action (checked by the controller). Only a saved view shared with the whole company
/// (ShareScope Tenant) may be used: a private view would colour other people's boards by a filter they cannot see. The palette key is
/// checked against the fixed list here, never trusted from the client.
/// </summary>
[ScopedLifetime]
public class BoardColorRuleService(IServiceConfiguration serviceConfiguration)
    : ServiceBase(serviceConfiguration), IBoardColorRuleService
{
    public const int MaxRules = BoardSignalsService.MaxColorRules;

    /// <summary>Reordering first parks the rules at ordinals above any real one, so the unique index on Ordinal is never violated halfway.</summary>
    private const int ParkingOffset = 1000;

    public async Task<ListItemsModel<BoardColorRuleModel>> List()
        => new() { Items = await LoadRules() };

    public async Task<BoardColorSettingsModel> GetSettings()
    {
        var company = await TenantContext.Company.AsNoTracking()
            .Select(x => new { x.BoardCardColorMode, x.BoardCardPills })
            .FirstOrDefaultAsync();

        return new BoardColorSettingsModel
        {
            ColorMode = company?.BoardCardColorMode ?? BoardCardColorModeConstants.StageTime,
            Pills = company?.BoardCardPills?.ToList(),
            Rules = await LoadRules(),
        };
    }

    public async Task<BoardColorRuleModel> Create(SaveBoardColorRuleModel model)
    {
        model.Validate();
        await RequireUsableView(model.SavedViewId);

        var existing = await TenantContext.BoardCardColorRule.Select(x => x.Ordinal).ToListAsync();
        if (existing.Count >= MaxRules)
            throw new RequestValidationException(nameof(SaveBoardColorRuleModel.SavedViewId), $"At most {MaxRules} colour rules can be set up.");

        var entity = new BoardCardColorRuleEntity
        {
            SavedViewId = model.SavedViewId,
            ColorKey = BoardColorPalette.Normalize(model.ColorKey)!,
            Ordinal = existing.Count == 0 ? 0 : existing.Max() + 1,
        };
        TenantContext.BoardCardColorRule.Add(entity);
        await TenantContext.SaveChangesAsync();

        return await GetModel(entity.Id);
    }

    public async Task<BoardColorRuleModel> Update(Guid id, SaveBoardColorRuleModel model)
    {
        model.Validate();

        var entity = await TenantContext.BoardCardColorRule
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        await RequireUsableView(model.SavedViewId);

        entity.SavedViewId = model.SavedViewId;
        entity.ColorKey = BoardColorPalette.Normalize(model.ColorKey)!;
        await TenantContext.SaveChangesAsync();

        return await GetModel(id);
    }

    public async Task Delete(Guid id)
    {
        var entity = await TenantContext.BoardCardColorRule
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Delete));

        TenantContext.BoardCardColorRule.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }

    public async Task<ListItemsModel<BoardColorRuleModel>> Reorder(ReorderBoardColorRulesModel model)
    {
        model.Validate();

        var rules = await TenantContext.BoardCardColorRule.ToListAsync();
        if (model.RuleIds.Count != rules.Count || !rules.Select(x => x.Id).ToHashSet().SetEquals(model.RuleIds))
            throw new RequestValidationException(nameof(ReorderBoardColorRulesModel.RuleIds), "RuleIds must list every colour rule exactly once.");

        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction = null;
        if (TenantContext.Database.IsRelational())
            transaction = await TenantContext.Database.BeginTransactionAsync();

        try
        {
            foreach (var rule in rules)
                rule.Ordinal = ParkingOffset + model.RuleIds.IndexOf(rule.Id);
            await TenantContext.SaveChangesAsync();

            foreach (var rule in rules)
                rule.Ordinal = model.RuleIds.IndexOf(rule.Id);
            await TenantContext.SaveChangesAsync();

            if (transaction != null)
                await transaction.CommitAsync();
        }
        finally
        {
            if (transaction != null)
                await transaction.DisposeAsync();
        }

        return new ListItemsModel<BoardColorRuleModel> { Items = await LoadRules() };
    }

    /// <summary>The view must exist (a private view of someone else is "not found", like everywhere saved views are read) and be shared with
    /// the whole company and be a board view: a private view would colour boards by a filter their viewers cannot see.</summary>
    private async Task RequireUsableView(Guid savedViewId)
    {
        var userId = UserContextService.UserId;
        var view = await TenantContext.SavedView.AsNoTracking()
            .Where(x => x.Id == savedViewId && (x.OwnerUserId == userId || x.ShareScope == SavedViewShareScopeConstants.Tenant))
            .Select(x => new { x.ShareScope, x.Subject })
            .FirstOrDefaultAsync();
        if (view == null)
            throw new KeyNotFoundException($"{nameof(RequireUsableView)}: SavedView {savedViewId} not found.");

        if (view.ShareScope != SavedViewShareScopeConstants.Tenant)
            throw new RequestValidationException(nameof(SaveBoardColorRuleModel.SavedViewId),
                "A colour rule can only use a saved view that is shared with the whole company: a private view would colour other people's boards.");

        if (view.Subject != SavedViewSubjectConstants.TicketBoard)
            throw new RequestValidationException(nameof(SaveBoardColorRuleModel.SavedViewId), "A colour rule can only use a saved view of the board.");
    }

    private async Task<BoardColorRuleModel> GetModel(Guid id)
        => (await LoadRules()).First(x => x.Id == id);

    private async Task<List<BoardColorRuleModel>> LoadRules()
        => await TenantContext.BoardCardColorRule.AsNoTracking()
            .OrderBy(x => x.Ordinal)
            .Select(x => new BoardColorRuleModel
            {
                Id = x.Id,
                SavedViewId = x.SavedViewId,
                SavedViewName = x.SavedView!.Name,
                ColorKey = x.ColorKey,
                Ordinal = x.Ordinal,
            })
            .ToListAsync();
}
