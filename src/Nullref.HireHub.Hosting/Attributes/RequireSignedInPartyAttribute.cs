using Microsoft.AspNetCore.Mvc.Filters;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using static Nullref.Common.ModelBases.CommonExtensions;

namespace Nullref.HireHub.Hosting.Attributes;

/// <summary>For an action both sides of the mobile app may call (sign out, push registration): the caller is either a federated staff user
/// (<see cref="IUserContextService.HasUserValue"/> and a tenant, as <see cref="RequireStaffContextAttribute"/> requires) or an authenticated candidate
/// (<see cref="ICandidateContextService.HasCandidate"/>, filled by <see cref="Middleware.SharedCandidateContextMiddleware"/>). Pair it with
/// <c>[Authorize(AuthenticationSchemes = "Bearer,CandidateBearer")]</c> on the controller so both schemes are accepted; anything else is a 401.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public class RequireSignedInPartyAttribute : TypeFilterAttribute
{
    public RequireSignedInPartyAttribute() : base(typeof(RequireSignedInPartyFilter))
    {
    }
}

public class RequireSignedInPartyFilter : IAsyncActionFilter
{
    private readonly IUserContextService _userContextService;
    private readonly ICandidateContextService _candidateContextService;

    public RequireSignedInPartyFilter(IUserContextService userContextService, ICandidateContextService candidateContextService)
    {
        _userContextService = userContextService.ThrowIfArgumentNull();
        _candidateContextService = candidateContextService.ThrowIfArgumentNull();
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var staff = _userContextService.HasUserValue && _userContextService.TenantId != Guid.Empty;
        if (!staff && !_candidateContextService.HasCandidate)
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        await next();
    }
}
