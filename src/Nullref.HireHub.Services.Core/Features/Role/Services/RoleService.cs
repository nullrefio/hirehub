using Nullref.HireHub.Services.Core.Features.Role.Models;
using Nullref.HireHub.Services.Core.Features.Role.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Role.Services;

public interface IRoleService
{
    [QueryMethod]
    Task<ListItemsModel<RoleModel>> List();
    [CommandMethod]
    Task<RoleModel> Create(CreateRoleModel model);
    [CommandMethod]
    Task<RoleModel> Update(Guid id, UpdateRoleModel model);
    [CommandMethod]
    Task Delete(Guid id);
}

/// <summary>ManageRoles-gated CRUD. Built-in default roles (IsEditable=false) are seeded by
/// TenantSeedDataService and rejected here (RoleNotEditableException) rather than silently
/// allowed — losing the ability to rename/reassign/delete "Admin" out from under a tenant would
/// be a self-lockout risk.</summary>
[ScopedLifetime]
public class RoleService(IServiceConfiguration serviceConfiguration) : ServiceBase(serviceConfiguration), IRoleService
{
    public async Task<ListItemsModel<RoleModel>> List()
        => new ListItemsModel<RoleModel> { Items = await TenantContext.Role.AsNoTracking().OrderBy(x => x.Name).Select(x => x.ToModel()).ToListAsync() };

    public async Task<RoleModel> Create(CreateRoleModel model)
    {
        var entity = new TenantDataContext.Entity.Role
        {
            Name = model.Name,
            Permissions = model.Permissions,
            IsEditable = true,
        };

        TenantContext.Role.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<RoleModel> Update(Guid id, UpdateRoleModel model)
    {
        var entity = await TenantContext.Role
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        if (!entity.IsEditable)
            throw new RoleNotEditableException($"'{entity.Name}' is a built-in role and cannot be edited.");

        entity.Name = model.Name;
        entity.Permissions = model.Permissions;

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task Delete(Guid id)
    {
        var entity = await TenantContext.Role
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Delete));

        if (!entity.IsEditable)
            throw new RoleNotEditableException($"'{entity.Name}' is a built-in role and cannot be deleted.");

        TenantContext.Role.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }
}
