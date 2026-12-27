using Nullref.HireHub.Services.Core.Features.Role.Models;
using Nullref.HireHub.Services.Core.Features.Role.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Role.Services;

public class RoleServiceTests : TestBase
{
    [Fact]
    public async Task Update_BuiltInRole_ThrowsRoleNotEditable()
    {
        var service = GetService<RoleService>();

        await Assert.ThrowsAsync<RoleNotEditableException>(() =>
            service.Update(AdminRoleId, new UpdateRoleModel { Name = "Super Admin", Permissions = [] }));
    }

    [Fact]
    public async Task Delete_BuiltInRole_ThrowsRoleNotEditable()
    {
        var service = GetService<RoleService>();

        await Assert.ThrowsAsync<RoleNotEditableException>(() => service.Delete(RecruiterRoleId));
    }

    [Fact]
    public async Task Create_CustomRole_IsEditable()
    {
        var service = GetService<RoleService>();

        var role = await service.Create(new CreateRoleModel { Name = "Interviewer", Permissions = [PermissionConstants.ViewCandidates] });

        Assert.True(role.IsEditable);

        var updated = await service.Update(role.Id, new UpdateRoleModel { Name = "Interviewer II", Permissions = [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard] });
        Assert.Equal("Interviewer II", updated.Name);
        Assert.Equal(2, updated.Permissions.Count);

        await service.Delete(role.Id);
        var remaining = (await service.List()).Items;
        Assert.DoesNotContain(remaining, x => x.Id == role.Id);
    }
}
