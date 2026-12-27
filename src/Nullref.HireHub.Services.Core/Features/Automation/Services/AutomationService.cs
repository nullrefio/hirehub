using Nullref.Common.EFFunctional;
using Nullref.HireHub.Services.Core.Features.Automation.Models;
using Nullref.HireHub.Services.Core.Features.Automation.Utilities;
using Nullref.HireHub.Services.Core.Features.SavedView.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Automation.Services;

public interface IAutomationService
{
    [QueryMethod]
    Task<PaginatedResponseModel<AutomationRuleModel>> List(AutomationRuleQueryModel query);

    [QueryMethod]
    Task<AutomationRuleModel> Get(Guid id);

    [CommandMethod]
    Task<AutomationRuleModel> Create(CreateAutomationRuleModel model);

    [CommandMethod]
    Task<AutomationRuleModel> Update(Guid id, UpdateAutomationRuleModel model);

    /// <summary>Cascades the AutomationRule's own AutomationAction rows AND its AutomationRun
    /// history — TIER0-CHUNK17-SPEC.md §4 configures AutomationRun.AutomationRuleId as Cascade
    /// on delete too (confirmed against the real AutomationRunConfiguration.cs), so a run has no
    /// independent life past its own rule's deletion, correcting §0 Decision 8's "runs stay for
    /// audit" framing per §10's own instruction to re-check this against the FK. See this
    /// method's own doc comment and AutomationServiceTests for the test that exercises it.</summary>
    [CommandMethod]
    Task Delete(Guid id);

    [CommandMethod]
    Task<AutomationActionModel> AddAction(Guid automationRuleId, CreateAutomationActionModel model);

    [CommandMethod]
    Task<AutomationActionModel> UpdateAction(Guid actionId, UpdateAutomationActionModel model);

    [CommandMethod]
    Task DeleteAction(Guid actionId);

    [QueryMethod]
    Task<PaginatedResponseModel<AutomationRunModel>> ListRuns(Guid automationRuleId, AutomationRunQueryModel query);
}

/// <summary>
/// CRUD for AutomationRule/AutomationAction (TIER0-CHUNK17-SPEC.md §7, Session 3) — pure
/// automation configuration, the same "CRUD over a small config object graph, gated by one
/// permission" shape TIER0-CHUNK16-SPEC.md's WorkflowService already established for
/// StageTransition/TransitionRule/TransitionEffect, mirrored closely here. An AutomationRule/
/// AutomationAction can be added, edited or removed at any time; the change applies to the very
/// next Fire(...) call (IAutomationTriggerService, Session 2), no draft/publish flow.
///
/// This service only reads/writes configuration and run history — it never calls Fire or
/// IAutomationActionExecutionService itself, so it has no part in, and needs no changes for, the
/// circular-DI resolution IAutomationActionExecutionService's own doc comment documents (Session
/// 2's flagged deviation).
/// </summary>
[ScopedLifetime]
public class AutomationService(IServiceConfiguration serviceConfiguration) : ServiceBase(serviceConfiguration), IAutomationService
{
    public async Task<PaginatedResponseModel<AutomationRuleModel>> List(AutomationRuleQueryModel query)
    {
        query.Validate();

        return await TenantContext.AutomationRule.AsNoTracking()
            .Include(x => x.Actions)
            .WhereNotNull(query.JobId, value => x => x.JobId == value)
            .WhereNotNull(query.TriggerKind, value => x => x.TriggerKind == value)
            .WhereNotNull(query.IsActive, value => x => x.IsActive == value)
            .OrderByDescending(x => x.CreatedTimestamp)
            .Mapper(query, x => x.ToModel())
            .ApplySearch()
            .ApplySort()
            .ToPagedModel();
    }

    public async Task<AutomationRuleModel> Get(Guid id)
    {
        var entity = await TenantContext.AutomationRule.AsNoTracking()
            .Include(x => x.Actions)
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Get));

        return entity.ToModel();
    }

    public async Task<AutomationRuleModel> Create(CreateAutomationRuleModel model)
    {
        model.Validate();

        if (model.JobId != null)
            await EnsureJobExists(model.JobId.Value, nameof(Create));

        var entity = new TenantDataContext.Entity.AutomationRule
        {
            Name = model.Name,
            JobId = model.JobId,
            TriggerKind = model.TriggerKind,
            TriggerStageId = model.TriggerStageId,
            TriggerDays = model.TriggerDays,
            Condition = model.Condition?.ToEntity(),
            IsActive = model.IsActive,
        };

        TenantContext.AutomationRule.Add(entity);
        await TenantContext.SaveChangesAsync();

        return await Get(entity.Id);
    }

    public async Task<AutomationRuleModel> Update(Guid id, UpdateAutomationRuleModel model)
    {
        model.Validate();

        var entity = await TenantContext.AutomationRule
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        if (model.JobId != null)
            await EnsureJobExists(model.JobId.Value, nameof(Update));

        entity.Name = model.Name;
        entity.JobId = model.JobId;
        entity.TriggerKind = model.TriggerKind;
        entity.TriggerStageId = model.TriggerStageId;
        entity.TriggerDays = model.TriggerDays;
        entity.Condition = model.Condition?.ToEntity();
        entity.IsActive = model.IsActive;

        await TenantContext.SaveChangesAsync();

        return await Get(id);
    }

    /// <summary>Cascades AutomationAction AND AutomationRun rows, both removed explicitly rather
    /// than left to the FK cascade -- EF will not cascade to dependents it hasn't loaded/tracked
    /// (WorkflowService.Delete's own comment documents the same InMemory-vs-Postgres behavior
    /// gap; this matters here for tests specifically, since InMemory has no real FK enforcement
    /// to fall back on). Both children ARE configured Cascade on AutomationRuleId
    /// (TIER0-CHUNK17-SPEC.md §4, confirmed against the real AutomationRunConfiguration.cs) --
    /// unlike TicketStageTransition history, an AutomationRun genuinely has no independent
    /// meaning once its rule is deleted, so this is a real behavior (both rows types go together
    /// on delete), not a testing-only side effect. §0 Decision 8's "why did this candidate get
    /// rejected must be answerable" framing describes AutomationRun while its rule still exists
    /// -- it does not claim runs survive the rule's own deletion, and §10's own test-writing
    /// instruction says explicitly to confirm this against the FK and correct the claim if
    /// runs do cascade away, which they do (see AutomationServiceTests).</summary>
    public async Task Delete(Guid id)
    {
        var entity = await TenantContext.AutomationRule
            .Include(x => x.Actions)
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Delete));

        var runs = await TenantContext.AutomationRun
            .Where(x => x.AutomationRuleId == id)
            .ToListAsync();

        TenantContext.AutomationRun.RemoveRange(runs);
        TenantContext.AutomationAction.RemoveRange(entity.Actions);
        TenantContext.AutomationRule.Remove(entity);

        await TenantContext.SaveChangesAsync();
    }

    public async Task<AutomationActionModel> AddAction(Guid automationRuleId, CreateAutomationActionModel model)
    {
        model.Validate();

        await TenantContext.AutomationRule.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == automationRuleId)
            .ThrowIfNotFoundAsync(nameof(AddAction));

        var entity = new TenantDataContext.Entity.AutomationAction
        {
            AutomationRuleId = automationRuleId,
            ActionKind = model.ActionKind,
            Config = model.Config.ToEntity(),
            Ordinal = model.Ordinal,
        };

        TenantContext.AutomationAction.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<AutomationActionModel> UpdateAction(Guid actionId, UpdateAutomationActionModel model)
    {
        model.Validate();

        var entity = await TenantContext.AutomationAction
            .FirstOrDefaultAsync(x => x.Id == actionId)
            .ThrowIfNotFoundAsync(nameof(UpdateAction));

        entity.ActionKind = model.ActionKind;
        entity.Config = model.Config.ToEntity();
        entity.Ordinal = model.Ordinal;

        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task DeleteAction(Guid actionId)
    {
        var entity = await TenantContext.AutomationAction
            .FirstOrDefaultAsync(x => x.Id == actionId)
            .ThrowIfNotFoundAsync(nameof(DeleteAction));

        TenantContext.AutomationAction.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }

    public async Task<PaginatedResponseModel<AutomationRunModel>> ListRuns(Guid automationRuleId, AutomationRunQueryModel query)
    {
        query.Validate();

        await TenantContext.AutomationRule.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == automationRuleId)
            .ThrowIfNotFoundAsync(nameof(ListRuns));

        return await TenantContext.AutomationRun.AsNoTracking()
            .Where(x => x.AutomationRuleId == automationRuleId)
            .OrderByDescending(x => x.TriggeredAt)
            .Mapper(query, x => x.ToModel())
            .ApplySearch()
            .ApplySort()
            .ToPagedModel();
    }

    private async Task EnsureJobExists(Guid jobId, string caller)
        => await TenantContext.Job.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == jobId)
            .ThrowIfNotFoundAsync(caller);
}
