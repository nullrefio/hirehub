using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Nullref.HireHub.Hosting.Exceptions;

namespace Nullref.HireHub.Hosting.Controllers;

/// <summary>
/// The one API convention type shared by every HireHub API host (RestApi, IntegrationApi, MobileApi). A host opts in with
/// <c>[assembly: ApiConventionType(typeof(DefaultApiResponses))]</c> in its Program.cs; MVC then documents the success and error
/// responses of every action whose name starts with one of the methods below (Get, Create, Update, Delete, ...) that has no
/// <c>[ProducesResponseType]</c> of its own. Controllers do NOT repeat these attributes per action. <see cref="CheckControllerActions"/>
/// is the guard a host's architecture test can call to enforce the action naming.
/// </summary>
[ExcludeFromCodeCoverage]
public static class DefaultApiResponses
{
    public static void CheckControllerActions(Assembly asm)
    {
        var allActions = asm.GetTypes()
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type))
            .SelectMany(type =>
                type.GetMethods(BindingFlags.Instance | BindingFlags.DeclaredOnly | BindingFlags.Public))
            .Where(method => !method.IsSpecialName && method.GetCustomAttribute<NonActionAttribute>() is null)
            .Select(x => new
            {
                ControllerName = x.DeclaringType?.Name,
                ActionName = x.Name
            })
            .ToList();

        var withInvalidAccepted = allActions
            .Where(x => HasActionName(x.ActionName) && HasAcceptedName(x.ActionName))
            .Select(x => $"{x.ControllerName}.{x.ActionName}");
        var error = string.Join(Environment.NewLine, withInvalidAccepted);
        if (!string.IsNullOrEmpty(error))
        {
            throw new Exception("Accepted response cannot implement action name.\r\n" + error);
        }

        var actionsWithInvalidName = allActions
            .Where(x => !HasActionName(x.ActionName) && !HasAcceptedName(x.ActionName))
            .Select(x => $"{x.ControllerName}.{x.ActionName}");
        error = string.Join(Environment.NewLine, actionsWithInvalidName);
        if (!string.IsNullOrEmpty(error))
        {
            throw new Exception("Action has invalid name.\r\n" + error);
        }
    }

    private static bool HasActionName(string actionName)
    {
        return actionName.StartsWith(nameof(Get)) ||
               actionName.StartsWith(nameof(Create)) ||
               actionName.StartsWith(nameof(CreateNoReturn)) ||
               actionName.StartsWith(nameof(Update)) ||
               actionName.StartsWith(nameof(UpdateNoReturn)) ||
               actionName.StartsWith(nameof(Upsert)) ||
               actionName.StartsWith(nameof(Delete)) ||
               actionName.StartsWith(nameof(Upload)) ||
               actionName.StartsWith(nameof(Execute)) ||
               actionName.StartsWith(nameof(Queue));
    }

    private static bool HasAcceptedName(string actionName)
    {
        return actionName.EndsWith(nameof(Accepted));
    }

    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(UnprocessableEntityResponseModel), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status429TooManyRequests)]
    [ProducesDefaultResponseType(typeof(ValidationResponseModel))]
    [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
    public static void Get<T>(
        [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
        params int[] list)
    {
    }

    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(UnprocessableEntityResponseModel), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status429TooManyRequests)]
    [ProducesDefaultResponseType(typeof(ValidationResponseModel))]
    [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
    public static void GetNoReturn(
        [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
        params int[] list)
    {
    }

    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status429TooManyRequests)]
    [ProducesDefaultResponseType(typeof(ValidationResponseModel))]
    [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
    public static void GetFile(
        [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
        params int[] list)
    {
    }

    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(UnprocessableEntityResponseModel), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status429TooManyRequests)]
    [ProducesDefaultResponseType(typeof(ValidationResponseModel))]
    [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
    public static void CreateNoReturn(
        [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
        params int[] list)
    {
    }

    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(UnprocessableEntityResponseModel), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status429TooManyRequests)]
    [ProducesDefaultResponseType(typeof(ValidationResponseModel))]
    [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
    public static void Create(
        [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
        params int[] list)
    {
    }

    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(UnprocessableEntityResponseModel), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status429TooManyRequests)]
    [ProducesDefaultResponseType(typeof(ValidationResponseModel))]
    [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
    public static void UpdateNoReturn(
        [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
        params int[] list)
    {
    }

    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(UnprocessableEntityResponseModel), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status429TooManyRequests)]
    [ProducesDefaultResponseType(typeof(ValidationResponseModel))]
    [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
    public static void Update(
        [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
        params int[] list)
    {
    }

    /// <summary>Create-or-replace keyed by the caller's own id (IntegrationApi, devices): 201 when it created, 200 when it updated.</summary>
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(UnprocessableEntityResponseModel), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status429TooManyRequests)]
    [ProducesDefaultResponseType(typeof(ValidationResponseModel))]
    [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
    public static void Upsert(
        [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
        params int[] list)
    {
    }

    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(UnprocessableEntityResponseModel), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status429TooManyRequests)]
    [ProducesDefaultResponseType(typeof(ValidationResponseModel))]
    [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
    public static void Execute(
        [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
        params int[] list)
    {
    }

    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ErrorMessageResponseModel), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(UnprocessableEntityResponseModel), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status429TooManyRequests)]
    [ProducesDefaultResponseType(typeof(ValidationResponseModel))]
    [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
    public static void Delete(
        [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
        params int[] list)
    {
    }

    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(UnprocessableEntityResponseModel), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status429TooManyRequests)]
    [ProducesDefaultResponseType(typeof(ValidationResponseModel))]
    [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Suffix)]
    public static void Accepted(
    [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Suffix)]
        params int[] list)
    {
    }

    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status429TooManyRequests)]
    [ProducesDefaultResponseType(typeof(ValidationResponseModel))]
    [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
    public static void UploadNoReturn(
        [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
        params int[] list)
    {
    }

    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status429TooManyRequests)]
    [ProducesDefaultResponseType(typeof(ValidationResponseModel))]
    [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
    public static void Upload(
        [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
        params int[] list)
    {
    }

    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ValidationResponseModel), StatusCodes.Status429TooManyRequests)]
    [ProducesDefaultResponseType(typeof(ValidationResponseModel))]
    [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
    public static void Queue(
        [ApiConventionNameMatch(ApiConventionNameMatchBehavior.Prefix)]
        params int[] list)
    {
    }

}
