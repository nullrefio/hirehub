using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Email.Services;

public interface IOutcomeReasonService
{
    /// <summary>Optionally filtered by StageKind — the MoveStage gate needs "every valid reason
    /// for entering a Rejected/Withdrawn-kind stage".</summary>
    [QueryMethod]
    Task<ListItemsModel<OutcomeReasonModel>> List(StageKindConstants? stageKind = null);

    [QueryMethod]
    Task<OutcomeReasonModel> Get(Guid id);
    [CommandMethod]
    Task<OutcomeReasonModel> Create(SaveOutcomeReasonModel model);
    [CommandMethod]
    Task<OutcomeReasonModel> Update(Guid id, SaveOutcomeReasonModel model);

    /// <summary>Rejects if referenced by any TicketStageTransition.OutcomeReasonId — a real,
    /// Restrict-backed check (TIER0-CHUNK9-SPEC.md §4), unlike EmailTemplateService.Delete's
    /// no-op case.</summary>
    [CommandMethod]
    Task Delete(Guid id);
}

[ScopedLifetime]
public class OutcomeReasonService(IServiceConfiguration serviceConfiguration)
    : ServiceBase(serviceConfiguration), IOutcomeReasonService
{
    public async Task<ListItemsModel<OutcomeReasonModel>> List(StageKindConstants? stageKind = null)
    {
        var query = TenantContext.OutcomeReason.AsNoTracking().AsQueryable();

        if (stageKind.HasValue)
            query = query.Where(x => x.StageKind == stageKind.Value);

        return new ListItemsModel<OutcomeReasonModel> { Items = await query.OrderBy(x => x.Name).Select(x => x.ToModel()).ToListAsync() };
    }

    public async Task<OutcomeReasonModel> Get(Guid id)
    {
        var entity = await TenantContext.OutcomeReason.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Get));
        return entity.ToModel();
    }

    public async Task<OutcomeReasonModel> Create(SaveOutcomeReasonModel model)
    {
        model.Validate();

        var entity = new TenantDataContext.Entity.OutcomeReason
        {
            Name = model.Name,
            StageKind = model.StageKind,
            DefaultEmailTemplateId = model.DefaultEmailTemplateId,
        };

        TenantContext.OutcomeReason.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<OutcomeReasonModel> Update(Guid id, SaveOutcomeReasonModel model)
    {
        model.Validate();

        var entity = await TenantContext.OutcomeReason
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        entity.Name = model.Name;
        entity.StageKind = model.StageKind;
        entity.DefaultEmailTemplateId = model.DefaultEmailTemplateId;

        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task Delete(Guid id)
    {
        var entity = await TenantContext.OutcomeReason
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Delete));

        var isReferenced = await TenantContext.TicketStageTransition.AsNoTracking()
            .AnyAsync(x => x.OutcomeReasonId == id);

        if (isReferenced)
            throw new InvalidOperationException(
                $"{nameof(Delete)}: OutcomeReason {id} is referenced by historical stage transitions and cannot be deleted.");

        TenantContext.OutcomeReason.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }
}
