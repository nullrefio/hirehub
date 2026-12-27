using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Assignment.Services;

public interface IAssignmentCancellationReasonService
{
    /// <summary>The reasons in list order (sort order, then name). Only active ones unless <paramref name="includeInactive"/>. A tenant that has none yet gets the seven defaults first (<see cref="EnsureDefaults"/>): older tenants were provisioned before the fall-off report.</summary>
    [QueryMethod]
    Task<ListItemsModel<AssignmentCancellationReasonModel>> List(bool includeInactive);

    /// <summary>Adds a reason. 409 <c>reason_name_taken</c> when another reason has the name (case-insensitive). Audited.</summary>
    [CommandMethod]
    Task<AssignmentCancellationReasonModel> Create(SaveAssignmentCancellationReasonModel model);

    /// <summary>Changes a reason. Reasons are never deleted (past fall-offs point at them): switch <c>IsActive</c> off to retire one. 409 <c>reason_name_taken</c> as for create. Audited.</summary>
    [CommandMethod]
    Task<AssignmentCancellationReasonModel> Update(Guid id, SaveAssignmentCancellationReasonModel model);

    /// <summary>Installs the seven default reasons and returns how many were added, but only for a tenant that has <b>no</b> reason at all (one that renamed or retired the defaults is left alone), so it is safe to call wherever reasons must exist. Not exposed as a command.</summary>
    Task<int> EnsureDefaults();
}

/// <summary>The catalog of reasons for calling a placement off (Chunk 67a, deviation P7 of the 67 spec: the pattern of the credential types). Write only here; create and update are audited under <see cref="AuditSubjectTypeConstants.AssignmentCancellationReason"/>.
/// Read: ManageOutcomeReasons, ViewKanbanBoard or EditCandidates; write: ManageOutcomeReasons (both at the controller).</summary>
[ScopedLifetime]
public class AssignmentCancellationReasonService(IServiceConfiguration serviceConfiguration, IAuditService auditService)
    : ServiceBase(serviceConfiguration), IAssignmentCancellationReasonService
{
    public async Task<ListItemsModel<AssignmentCancellationReasonModel>> List(bool includeInactive)
    {
        await EnsureDefaults();
        var rows = await TenantContext.AssignmentCancellationReason.AsNoTracking()
            .Where(x => includeInactive || x.IsActive)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Name)
            .ToListAsync();
        return new ListItemsModel<AssignmentCancellationReasonModel> { Items = rows.Select(x => x.ToModel()).ToList() };
    }

    public async Task<AssignmentCancellationReasonModel> Create(SaveAssignmentCancellationReasonModel model)
    {
        model.Validate();
        var name = model.Name.Trim();
        await ThrowIfNameTaken(name, null);

        var entity = new TenantEntity.AssignmentCancellationReason();
        Apply(entity, model, name);
        TenantContext.AssignmentCancellationReason.Add(entity);
        await TenantContext.SaveChangesAsync();
        await Audit(entity.Id, AuditActionConstants.Create);
        return entity.ToModel();
    }

    public async Task<AssignmentCancellationReasonModel> Update(Guid id, SaveAssignmentCancellationReasonModel model)
    {
        model.Validate();
        var entity = await TenantContext.AssignmentCancellationReason.FirstOrDefaultAsync(x => x.Id == id);
        entity.ThrowIfNotFound(nameof(Update));

        var name = model.Name.Trim();
        await ThrowIfNameTaken(name, id);
        Apply(entity!, model, name);
        await TenantContext.SaveChangesAsync();
        await Audit(id, AuditActionConstants.Update);
        return entity!.ToModel();
    }

    public async Task<int> EnsureDefaults()
    {
        if (await TenantContext.AssignmentCancellationReason.AsNoTracking().AnyAsync())
            return 0;

        var rows = CancellationReasonCatalog.Missing(new HashSet<string>());
        TenantContext.AssignmentCancellationReason.AddRange(rows);
        try
        {
            await TenantContext.SaveChangesAsync();
            return rows.Count;
        }
        catch (DbUpdateException)
        {
            // Two first requests raced: the unique name index let one in. The other found the rows already there.
            TenantContext.ChangeTracker.Clear();
            return 0;
        }
    }

    private async Task ThrowIfNameTaken(string name, Guid? exceptId)
    {
        var lower = name.ToLower();
        if (await TenantContext.AssignmentCancellationReason.AsNoTracking().AnyAsync(x => x.Name.ToLower() == lower && x.Id != exceptId))
            throw new ConflictException("reason_name_taken", $"There is already a reason called {name}.");
    }

    private static void Apply(TenantEntity.AssignmentCancellationReason entity, SaveAssignmentCancellationReasonModel model, string name)
    {
        entity.Name = name;
        entity.DefaultCancelledBy = model.DefaultCancelledBy;
        entity.IsActive = model.IsActive;
        entity.SortOrder = model.SortOrder;
    }

    private Task Audit(Guid id, AuditActionConstants action)
        => auditService.Log(AuditSubjectTypeConstants.AssignmentCancellationReason, id, action, DataClassConstants.Administrative, PurposeCodeConstants.RoutineRecruiting);
}
