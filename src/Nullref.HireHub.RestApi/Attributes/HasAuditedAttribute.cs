using Microsoft.AspNetCore.Mvc.Filters;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using static Nullref.Common.ModelBases.CommonExtensions;

namespace Nullref.HireHub.RestApi.Attributes;

/// <summary>
/// Writes one AuditEntry row for a controller action AFTER it runs, but only when the action
/// actually succeeded (TIER0-CHUNK3-SPEC.md §7). Does not gate access itself - always place
/// [HasPermission]/[HasJobPermission] BEFORE this attribute on the action so a rejected request
/// short-circuits before this filter's body ever runs (ASP.NET Core executes same-Order action
/// filters in attribute declaration order); this filter does not duplicate that check.
///
/// subjectId is resolved from the route (routeParam, default "id") for a single-resource action
/// (View/Update/Delete). For a ListView/collection action there is no single subject - pass
/// routeParam: null and the entry is written with SubjectId = Guid.Empty, recording "a list
/// search happened" once, not one row per item returned.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public class HasAuditedAttribute : TypeFilterAttribute
{
    public HasAuditedAttribute(
        AuditSubjectTypeConstants subjectType, AuditActionConstants action,
        DataClassConstants dataClass, PurposeCodeConstants purposeCode, string? routeParam = "id")
        : base(typeof(AuditActionFilter))
    {
        // TypeFilterAttribute's ActivatorUtilities-based factory (Microsoft.AspNetCore.Mvc)
        // throws a NullReferenceException while building the constructor-argument type array if
        // any element of Arguments is a raw null (it calls a.GetType() per argument with no null
        // check), so the "no single subject" case below is passed through as string.Empty instead
        // of null and translated back to null before AuditActionFilter uses it.
        Arguments = [subjectType, action, dataClass, purposeCode, routeParam ?? string.Empty];
    }
}

public class AuditActionFilter : IAsyncActionFilter
{
    private readonly AuditSubjectTypeConstants _subjectType;
    private readonly AuditActionConstants _action;
    private readonly DataClassConstants _dataClass;
    private readonly PurposeCodeConstants _purposeCode;
    private readonly string? _routeParam;
    private readonly IAuditService _auditService;

    public AuditActionFilter(
        AuditSubjectTypeConstants subjectType, AuditActionConstants action,
        DataClassConstants dataClass, PurposeCodeConstants purposeCode, string? routeParam,
        IAuditService auditService)
    {
        _subjectType = subjectType;
        _action = action;
        _dataClass = dataClass;
        _purposeCode = purposeCode;
        _routeParam = string.IsNullOrEmpty(routeParam) ? null : routeParam;
        _auditService = auditService.ThrowIfArgumentNull();
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();

        // Nothing about a rejected/failed request gets logged by this filter yet
        // (TIER0-CHUNK3-SPEC.md §0 - AuditResultConstants.Denied is unused this chunk). An
        // upstream [HasPermission]/[HasJobPermission] short-circuit means this method body never
        // runs at all (see class doc comment); this guard additionally covers the action itself
        // throwing (e.g. ThrowIfNotFound) or returning a non-2xx result.
        if (executed.Exception != null && !executed.ExceptionHandled)
            return;

        if (executed.Result is ObjectResult { StatusCode: >= 300 } or StatusCodeResult { StatusCode: >= 300 })
            return;

        var subjectId = Guid.Empty;
        if (_routeParam != null
            && context.RouteData.Values.TryGetValue(_routeParam, out var raw)
            && Guid.TryParse(raw?.ToString(), out var parsed))
        {
            subjectId = parsed;
        }

        await _auditService.Log(_subjectType, subjectId, _action, _dataClass, _purposeCode);
    }
}
