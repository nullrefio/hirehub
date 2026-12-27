using Nullref.HireHub.Services.Core.Features.Permission.Models;

namespace Nullref.HireHub.Services.Core.Features.Permission.Services;

public interface IPermissionService
{
    /// <summary>The read-only catalog (for the Role-editor UI to render checkboxes against).</summary>
    [QueryMethod]
    Task<ListItemsModel<PermissionModel>> List();
}

[ScopedLifetime]
public class PermissionService(IServiceConfiguration serviceConfiguration) : ServiceBase(serviceConfiguration), IPermissionService
{
    public async Task<ListItemsModel<PermissionModel>> List()
        => new ListItemsModel<PermissionModel>
        {
            Items = await TenantContext.Permission.AsNoTracking().OrderBy(x => x.Category).ThenBy(x => x.DisplayName)
            .Select(x => new PermissionModel { Id = x.Id, Name = x.Name, DisplayName = x.DisplayName, Description = x.Description, Category = x.Category })
            .ToListAsync()
        };
}
