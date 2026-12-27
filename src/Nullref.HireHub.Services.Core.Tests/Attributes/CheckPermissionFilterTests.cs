using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.RestApi.Attributes;

namespace Nullref.HireHub.Services.Core.Tests.Attributes;

/// <summary>
/// CheckPermissionFilter (RestApi/Attributes/HasPermissionAttribute.cs) is the runtime behind
/// every [HasPermission(...)] controller action — covered directly here (constructed and
/// invoked with a minimal ActionExecutingContext) rather than through a full HTTP
/// request/WebApplicationFactory, since it has no other dependency than IUserContextService +
/// IUserAccountService.
/// </summary>
public class CheckPermissionFilterTests
{
    private sealed class FakeUserAccountService : IUserAccountService
    {
        private readonly HashSet<PermissionConstants> _permissions;
        public FakeUserAccountService(params PermissionConstants[] permissions) => _permissions = permissions.ToHashSet();

        public Task<ListItemsModel<Nullref.HireHub.Services.Core.Features.UserAccount.Models.UserAccountModel>> List() => throw new NotImplementedException();
        public Task<ListItemsModel<Nullref.HireHub.Services.Core.Features.UserAccount.Models.UserDirectoryEntryModel>> ListDirectory() => throw new NotImplementedException();
        public Task<Nullref.HireHub.Services.Core.Features.UserAccount.Models.UserAccountModel> Get(Guid id) => throw new NotImplementedException();
        public Task<Nullref.HireHub.Services.Core.Features.UserAccount.Models.UserAccountModel> Create(Nullref.HireHub.Services.Core.Features.UserAccount.Models.CreateUserAccountModel model) => throw new NotImplementedException();
        public Task<Nullref.HireHub.Services.Core.Features.UserAccount.Models.UserAccountModel> Update(Guid id, Nullref.HireHub.Services.Core.Features.UserAccount.Models.UpdateUserAccountModel model) => throw new NotImplementedException();
        public Task<HashSet<PermissionConstants>> GetEffectivePermissions(Guid userId) => Task.FromResult(_permissions);
        public Task<Nullref.HireHub.Services.Core.Features.UserAccount.Models.CurrentUserModel> GetCurrent() => throw new NotImplementedException();
        public Task<Nullref.HireHub.Services.Core.Features.UserAccount.Models.CurrentUserModel> UpdateCurrent(Nullref.HireHub.Services.Core.Features.UserAccount.Models.UpdateCurrentUserModel model) => throw new NotImplementedException();
    }

    private static ActionExecutingContext BuildContext()
    {
        var httpContext = new DefaultHttpContext();
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        return new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), controller: new object());
    }

    private static ActionExecutionDelegate NextThatRecordsCall(out Func<bool> wasCalled)
    {
        var called = false;
        wasCalled = () => called;
        return () =>
        {
            called = true;
            var httpContext = new DefaultHttpContext();
            var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
            return Task.FromResult(new ActionExecutedContext(actionContext, [], controller: new object()));
        };
    }

    [Fact]
    public async Task OnActionExecutionAsync_NoUserValue_Forbids()
    {
        var userContext = new UserContextModel(); // HasUserValue == false
        var filter = new CheckPermissionFilter([PermissionConstants.ViewCandidates], userContext, new FakeUserAccountService(PermissionConstants.ViewCandidates));
        var context = BuildContext();
        var next = NextThatRecordsCall(out var wasCalled);

        await filter.OnActionExecutionAsync(context, next);

        Assert.IsType<ForbidResult>(context.Result);
        Assert.False(wasCalled());
    }

    [Fact]
    public async Task OnActionExecutionAsync_UserLacksPermission_Forbids()
    {
        var userContext = new UserContextModel { UserId = Guid.NewGuid(), TenantId = Guid.NewGuid() };
        var filter = new CheckPermissionFilter([PermissionConstants.ManageUsers], userContext, new FakeUserAccountService(PermissionConstants.ViewCandidates));
        var context = BuildContext();
        var next = NextThatRecordsCall(out var wasCalled);

        await filter.OnActionExecutionAsync(context, next);

        Assert.IsType<ForbidResult>(context.Result);
        Assert.False(wasCalled());
    }

    [Fact]
    public async Task OnActionExecutionAsync_UserHasOneOfTheRequestedPermissions_CallsNext()
    {
        var userContext = new UserContextModel { UserId = Guid.NewGuid(), TenantId = Guid.NewGuid() };
        var filter = new CheckPermissionFilter(
            [PermissionConstants.ManageUsers, PermissionConstants.ViewCandidates],
            userContext,
            new FakeUserAccountService(PermissionConstants.ViewCandidates));
        var context = BuildContext();
        var next = NextThatRecordsCall(out var wasCalled);

        await filter.OnActionExecutionAsync(context, next);

        Assert.Null(context.Result);
        Assert.True(wasCalled());
    }

    [Fact]
    public async Task OnActionExecutionAsync_NoTenantId_Forbids()
    {
        var userContext = new UserContextModel { UserId = Guid.NewGuid(), TenantId = Guid.Empty };
        var filter = new CheckPermissionFilter([PermissionConstants.ViewCandidates], userContext, new FakeUserAccountService(PermissionConstants.ViewCandidates));
        var context = BuildContext();
        var next = NextThatRecordsCall(out var wasCalled);

        await filter.OnActionExecutionAsync(context, next);

        Assert.IsType<ForbidResult>(context.Result);
        Assert.False(wasCalled());
    }
}
