using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.RestApi.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.RestApi.ServiceInstallers;

namespace Nullref.HireHub.RestApi.Tests;

/// <summary>
/// Reflection/architecture checks around the "ApiToken" scheme, in the spirit of
/// <see cref="CandidateHubArchitectureTests"/>. Chunk 46a INVERTED these: machine authentication moved out of
/// the RestApi into the separate IntegrationApi host (whose own tests assert that every controller names the
/// scheme), so here the rule is that NOTHING in the RestApi mentions it. The staff admin CRUD
/// (<see cref="ApiTokenController"/>) stays, on the default staff scheme.
/// </summary>
public class ApiTokenArchitectureTests
{
    private static readonly Regex MachineRoute = new(@"^(~/|/)?api/v\{version:apiVersion\}/machine(/|$)", RegexOptions.IgnoreCase);

    private static IEnumerable<Type> Controllers()
        => typeof(ApiControllerBase).Assembly.GetTypes()
            .Where(x => !x.IsAbstract && typeof(ControllerBase).IsAssignableFrom(x));

    private static IEnumerable<AuthorizeAttribute> AuthorizeAttributes(Type controller)
        => controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true)
            .Concat(controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .SelectMany(x => x.GetCustomAttributes<AuthorizeAttribute>(inherit: true)));

    private static IEnumerable<MethodInfo> Actions(Type controller)
        => controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(x => x.GetCustomAttributes<HttpMethodAttribute>(inherit: true).Any());

    [Fact]
    public void NoControllerNamesTheApiTokenScheme()
    {
        var offenders = Controllers()
            .Where(x => AuthorizeAttributes(x).Any(a => (a.AuthenticationSchemes ?? string.Empty)
                .Split(',', StringSplitOptions.TrimEntries)
                .Contains(ApiTokenAuthDefaults.Scheme)))
            .Select(x => x.Name)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void NoControllerOrActionIsRoutedUnderTheOldMachinePrefix()
    {
        var offenders = Controllers()
            .Where(x => x.GetCustomAttributes<RouteAttribute>(inherit: true).Any(a => MachineRoute.IsMatch(a.Template))
                || x.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                    .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>(inherit: true))
                    .Any(a => a.Template != null && MachineRoute.IsMatch(a.Template)))
            .Select(x => x.Name)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void TheMachinePingControllerAndTheApiTokenPlumbingAreGoneFromTheRestApiAssembly()
    {
        var names = typeof(ApiControllerBase).Assembly.GetTypes().Select(x => x.Name).ToHashSet();

        Assert.DoesNotContain("MachinePingController", names);
        Assert.DoesNotContain("ApiTokenAuthenticationHandler", names);
        Assert.DoesNotContain("ApiTokenContextMiddleware", names);
        Assert.DoesNotContain("ApiTokenClaimTypes", names);
        Assert.DoesNotContain("ApiTokenAuthDefaults", names);
    }

    [Fact]
    public void TheAdminController_EveryActionRequiresManageCompanySettings_OnTheDefaultScheme()
    {
        var authorize = Assert.Single(typeof(ApiTokenController).GetCustomAttributes<AuthorizeAttribute>(inherit: true));
        Assert.Null(authorize.AuthenticationSchemes);

        var actions = Actions(typeof(ApiTokenController)).ToList();
        Assert.Equal(3, actions.Count);
        foreach (var action in actions)
        {
            var filter = Assert.Single(action.GetCustomAttributes<HasPermissionAttribute>(inherit: true));
            var permissions = (PermissionConstants[])filter.Arguments![0];
            Assert.Equal([PermissionConstants.ManageCompanySettings], permissions);
            Assert.DoesNotContain(action.GetCustomAttributes(inherit: true), x => x is AllowAnonymousAttribute);
        }
    }

    [Fact]
    public void TheIntegrationClientController_EveryActionRequiresManageCompanySettings_OnTheDefaultScheme()
    {
        var authorize = Assert.Single(typeof(IntegrationClientController).GetCustomAttributes<AuthorizeAttribute>(inherit: true));
        Assert.Null(authorize.AuthenticationSchemes);

        var actions = Actions(typeof(IntegrationClientController)).ToList();
        Assert.Equal(5, actions.Count);
        foreach (var action in actions)
        {
            var filter = Assert.Single(action.GetCustomAttributes<HasPermissionAttribute>(inherit: true));
            Assert.Equal([PermissionConstants.ManageCompanySettings], (PermissionConstants[])filter.Arguments![0]);
            Assert.DoesNotContain(action.GetCustomAttributes(inherit: true), x => x is AllowAnonymousAttribute);
        }
    }

    [Fact]
    public void ApiTokenScheme_HasItsOwnNameAndIsNotTheStaffOrCandidateScheme()
    {
        Assert.Equal("ApiToken", ApiTokenAuthDefaults.Scheme);
        Assert.NotEqual(CandidateAuthDefaults.Scheme, ApiTokenAuthDefaults.Scheme);
        Assert.NotEqual("Bearer", ApiTokenAuthDefaults.Scheme);
    }
}
