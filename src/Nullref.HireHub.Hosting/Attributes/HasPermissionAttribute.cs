using Microsoft.AspNetCore.Mvc.Filters;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using static Nullref.Common.ModelBases.CommonExtensions;

namespace Nullref.HireHub.Hosting.Attributes;

/// <summary>Gates a controller action behind one or more PermissionConstants
/// (CONVENTIONS.md §9), simplified to read TenantId straight off
/// IUserContextService (already populated by UserFederationMiddleware/TenantIdContextMiddleware)
/// instead of re-parsing the access token.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public class HasPermissionAttribute : TypeFilterAttribute
{
    public HasPermissionAttribute(PermissionConstants permission) : base(typeof(CheckPermissionFilter))
    {
        Arguments = [new[] { permission }];
    }

    public HasPermissionAttribute(params PermissionConstants[] permissions) : base(typeof(CheckPermissionFilter))
    {
        Arguments = [permissions];
    }
}

/// <summary>Opts a controller/action out of the "every action needs [HasPermission]" convention
/// (CONVENTIONS.md §9) — e.g. AuthController.Login, which runs before a caller has any
/// permissions to check.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class HasPermissionSkipValidateAttribute : Attribute
{
}

/// <summary>For an action that needs no particular permission but must belong to a federated staff user: the token's user maps to an ACTIVE account of a
/// tenant (<see cref="IUserContextService.HasUserValue"/> and a TenantId). The staff federation middleware only stamps the tenant for such users, so a
/// valid access token of a since-deactivated or unmapped user gets a 401 here instead of reaching a service with no tenant. The MobileApi puts it next to
/// <see cref="HasPermissionSkipValidateAttribute"/> on the "my profile / my devices" controllers.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public class RequireStaffContextAttribute : TypeFilterAttribute
{
    public RequireStaffContextAttribute() : base(typeof(RequireStaffContextFilter))
    {
    }
}

public class RequireStaffContextFilter : IAsyncActionFilter
{
    private readonly IUserContextService _userContextService;

    public RequireStaffContextFilter(IUserContextService userContextService)
    {
        _userContextService = userContextService.ThrowIfArgumentNull();
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!_userContextService.HasUserValue || _userContextService.TenantId == Guid.Empty)
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        await next();
    }
}

public class CheckPermissionFilter : IAsyncActionFilter
{
    private readonly PermissionConstants[] _permissions;
    private readonly IUserContextService _userContextService;
    private readonly IUserAccountService _userAccountService;

    public CheckPermissionFilter(PermissionConstants[] permissions, IUserContextService userContextService, IUserAccountService userAccountService)
    {
        _permissions = permissions.ThrowIfArgumentNull();
        _userContextService = userContextService.ThrowIfArgumentNull();
        _userAccountService = userAccountService.ThrowIfArgumentNull();
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!_userContextService.HasUserValue || _userContextService.TenantId == Guid.Empty)
        {
            context.Result = new ForbidResult();
            return;
        }

        var effectivePermissions = await _userAccountService.GetEffectivePermissions(_userContextService.UserId);

        if (_permissions.Any(effectivePermissions.Contains))
        {
            await next();
            return;
        }

        context.Result = new ForbidResult();
    }
}

/// <summary>Gates a single-resource action (a route with a {routeParam} segment naming a Job or
/// a Ticket) behind a PermissionConstants, falling back to a job-scoped grant
/// (IJobAuthorizationService) when the caller lacks the permission tenant-wide, instead of
/// forbidding outright (TIER0-CHUNK2-SPEC.md §4/§6). Does NOT replace [HasPermission] — actions
/// with no single resource id (List, GetBoard) keep using that; see [HasJobListPermission] for
/// those.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public class HasJobPermissionAttribute : TypeFilterAttribute
{
    public HasJobPermissionAttribute(PermissionConstants permission, JobResourceKind resource, string routeParam = "id")
        : base(typeof(CheckJobPermissionFilter))
    {
        Arguments = [permission, resource, routeParam];
    }
}

public class CheckJobPermissionFilter : IAsyncActionFilter
{
    private readonly PermissionConstants _permission;
    private readonly JobResourceKind _resource;
    private readonly string _routeParam;
    private readonly IUserContextService _userContextService;
    private readonly IUserAccountService _userAccountService;
    private readonly IJobAuthorizationService _jobAuthorizationService;

    public CheckJobPermissionFilter(
        PermissionConstants permission, JobResourceKind resource, string routeParam,
        IUserContextService userContextService, IUserAccountService userAccountService, IJobAuthorizationService jobAuthorizationService)
    {
        _permission = permission;
        _resource = resource;
        _routeParam = routeParam.ThrowIfArgumentNull();
        _userContextService = userContextService.ThrowIfArgumentNull();
        _userAccountService = userAccountService.ThrowIfArgumentNull();
        _jobAuthorizationService = jobAuthorizationService.ThrowIfArgumentNull();
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!_userContextService.HasUserValue || _userContextService.TenantId == Guid.Empty)
        {
            context.Result = new ForbidResult();
            return;
        }

        // Fast path: tenant-wide permission, same resolution and same result as [HasPermission].
        var effectivePermissions = await _userAccountService.GetEffectivePermissions(_userContextService.UserId);
        if (effectivePermissions.Contains(_permission))
        {
            await next();
            return;
        }

        if (!context.RouteData.Values.TryGetValue(_routeParam, out var raw) || !Guid.TryParse(raw?.ToString(), out var resourceId))
        {
            context.Result = new ForbidResult();
            return;
        }

        var granted = await _jobAuthorizationService.HasResourcePermission(_userContextService.UserId, resourceId, _resource, _permission);
        if (granted)
        {
            await next();
            return;
        }

        context.Result = new ForbidResult();
    }
}

/// <summary>Gates a list-shaped action (List, GetBoard — no single resource id in the route)
/// behind a PermissionConstants tenant-wide, OR at least one job-scoped grant implying it
/// somewhere. Actual per-job filtering of the returned rows is the SERVICE's job
/// (TicketService.ApplyVisibility) — this filter only decides whether the caller may reach the
/// endpoint at all, the same way [HasPermission] does today (TIER0-CHUNK2-SPEC.md §5/§7's
/// list-endpoint scoping; the exact controller-level gate for this case wasn't spelled out in
/// the spec's Step 4, this is the implementation decision that fulfils its intent).</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public class HasJobListPermissionAttribute : TypeFilterAttribute
{
    public HasJobListPermissionAttribute(PermissionConstants permission) : base(typeof(CheckJobListPermissionFilter))
    {
        Arguments = [permission];
    }
}

public class CheckJobListPermissionFilter : IAsyncActionFilter
{
    private readonly PermissionConstants _permission;
    private readonly IUserContextService _userContextService;
    private readonly IUserAccountService _userAccountService;
    private readonly IJobAuthorizationService _jobAuthorizationService;

    public CheckJobListPermissionFilter(
        PermissionConstants permission,
        IUserContextService userContextService, IUserAccountService userAccountService, IJobAuthorizationService jobAuthorizationService)
    {
        _permission = permission;
        _userContextService = userContextService.ThrowIfArgumentNull();
        _userAccountService = userAccountService.ThrowIfArgumentNull();
        _jobAuthorizationService = jobAuthorizationService.ThrowIfArgumentNull();
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!_userContextService.HasUserValue || _userContextService.TenantId == Guid.Empty)
        {
            context.Result = new ForbidResult();
            return;
        }

        var effectivePermissions = await _userAccountService.GetEffectivePermissions(_userContextService.UserId);
        if (effectivePermissions.Contains(_permission))
        {
            await next();
            return;
        }

        var accessibleJobIds = await _jobAuthorizationService.GetAccessibleJobIds(_userContextService.UserId, _permission);
        if (accessibleJobIds.Count > 0)
        {
            await next();
            return;
        }

        context.Result = new ForbidResult();
    }
}
