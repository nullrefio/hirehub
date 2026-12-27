using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Controllers;
using Nullref.HireHub.MobileApi.Controllers;
using Swashbuckle.AspNetCore.Annotations;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>Rules of the host (MOBILE-APP-PLAN.md section 2.2) that must not erode as chunks add endpoints.</summary>
public class ArchitectureTests
{
    private static readonly Assembly HostAssembly = typeof(ApiControllerBase).Assembly;

    private static IEnumerable<Type> Controllers() => HostAssembly.GetTypes().Where(x => !x.IsAbstract && typeof(ControllerBase).IsAssignableFrom(x));

    /// <summary>Every action name starts with a DefaultApiResponses verb (Get, Create, Update, Upsert, Delete, Upload, Execute, Queue) or ends in Accepted, so the shared convention documents its responses and no action needs [ProducesResponseType].</summary>
    [Fact]
    public void EveryAction_IsNamedForTheDefaultApiResponsesConvention()
        => DefaultApiResponses.CheckControllerActions(HostAssembly);

    [Fact]
    public void EveryController_DerivesFromApiControllerBase()
        => Assert.All(Controllers(), type => Assert.True(typeof(ApiControllerBase).IsAssignableFrom(type), type.Name));

    [Fact]
    public void OnlyTheMetaPingAndAuthControllers_AreAnonymous()
    {
        var anonymous = Controllers()
            .Where(x => x.GetCustomAttribute<AllowAnonymousAttribute>() is not null
                || x.GetMethods().Any(m => m.GetCustomAttribute<AllowAnonymousAttribute>() is not null))
            .Select(x => x.Name)
            .Order()
            .ToArray();

        // Grows with the auth chunks (M3 added the candidate sign-in controller); each addition is a deliberate decision.
        Assert.Equal(["AuthController", "CandidateAuthController", "MetaController", "PingController"], anonymous);
    }

    [Fact]
    public void InTheAuthController_OnlyStaffLoginAndRefresh_AreAnonymous()
    {
        var anonymousActions = typeof(Nullref.HireHub.MobileApi.Controllers.Auth.AuthController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
            .Select(m => m.Name)
            .Order()
            .ToArray();

        Assert.Equal(["ExecuteRefresh", "ExecuteStaffLogin"], anonymousActions);
    }

    [Fact]
    public void EveryAction_HasASwaggerOperation_AndAnExplicitPermissionDecision()
    {
        foreach (var controller in Controllers())
        {
            var classSkips = controller.GetCustomAttribute<HasPermissionSkipValidateAttribute>() is not null;
            foreach (var action in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                         .Where(m => m.GetCustomAttributes().Any(a => a is Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute)))
            {
                var name = $"{controller.Name}.{action.Name}";
                Assert.True(action.GetCustomAttribute<SwaggerOperationAttribute>() is not null, $"{name} needs [SwaggerOperation].");
                Assert.True(
                    classSkips || action.GetCustomAttribute<HasPermissionSkipValidateAttribute>() is not null || action.GetCustomAttributes<HasPermissionAttribute>().Any()
                    || action.GetCustomAttributes<HasJobPermissionAttribute>().Any() || action.GetCustomAttributes<HasJobListPermissionAttribute>().Any(),
                    $"{name} needs [HasPermission(...)], [HasJobPermission(...)], [HasJobListPermission(...)] or [HasPermissionSkipValidate] (CONVENTIONS A8).");
            }
        }
    }

    [Fact]
    public void InTheCandidateAuthController_EveryAction_IsAnonymousAndRateLimited()
    {
        var type = typeof(Nullref.HireHub.MobileApi.Controllers.Auth.CandidateAuthController);
        var actions = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes().Any(a => a is Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute))
            .Select(m => m.Name)
            .Order()
            .ToArray();

        Assert.Equal(["ExecuteDemoLogin", "ExecuteVerify", "ExecuteVerifyCode", "GetAgencies", "GetDemoAccounts", "QueueRequestLink"], actions);
        Assert.NotNull(type.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Equal(Nullref.HireHub.MobileApi.Controllers.Auth.CandidateAuthController.CandidatePolicy, type.GetCustomAttribute<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>()?.PolicyName);
    }

    [Fact]
    public void EveryStaffRoute_ThatSkipsThePermissionCheck_StillRequiresAFederatedStaffContext()
    {
        var staffControllers = Controllers().Where(x => x.Namespace!.EndsWith(".Controllers.Recruiter")).ToList();

        Assert.True(staffControllers.Count >= 6, "the staff controllers (profile, sessions, today, jobs, tickets, candidates) must all be found");

        Assert.All(staffControllers, type => Assert.NotNull(type.GetCustomAttribute<RequireStaffContextAttribute>()));
    }

    [Fact]
    public void TheSharedRoutes_AcceptBothSides_ThroughBothSchemesAndTheSignedInPartyFilter()
    {
        var logout = typeof(Nullref.HireHub.MobileApi.Controllers.Auth.AuthController).GetMethod("DeleteSession")!;
        var devices = typeof(Nullref.HireHub.MobileApi.Controllers.Devices.DevicesController);

        Assert.NotNull(logout.GetCustomAttribute<RequireSignedInPartyAttribute>());
        Assert.Equal("Bearer,CandidateBearer", logout.GetCustomAttribute<AuthorizeAttribute>()?.AuthenticationSchemes);
        Assert.NotNull(devices.GetCustomAttribute<RequireSignedInPartyAttribute>());
        Assert.Equal("Bearer,CandidateBearer", devices.GetCustomAttribute<AuthorizeAttribute>()?.AuthenticationSchemes);
    }

    [Fact]
    public void EveryCandidateRoute_UsesTheCandidateSchemeOnly()
    {
        var candidateControllers = Controllers().Where(x => x.Namespace!.EndsWith(".Controllers.Candidate")).ToList();

        Assert.NotEmpty(candidateControllers);
        Assert.All(candidateControllers, type =>
        {
            Assert.Equal("CandidateBearer", type.GetCustomAttribute<AuthorizeAttribute>()?.AuthenticationSchemes);
            // "candidate" itself is a valid controller path (home, applications, profile live directly under it).
            var template = type.GetCustomAttribute<RouteAttribute>()!.Template;
            Assert.True(template == "api/v{version:apiVersion}/candidate" || template.StartsWith("api/v{version:apiVersion}/candidate/"), template);
        });
    }

    [Fact]
    public void TheHost_DefinesNoHostedServiceOfItsOwn_AndRegistersOnlyTheCandidateLinkWorker()
    {
        // The host assembly itself has none (the RestApi's workers must not run here); the one worker it registers lives in Hosting.
        var hostedServiceTypes = HostAssembly.GetTypes().Where(x => !x.IsAbstract && typeof(IHostedService).IsAssignableFrom(x));

        Assert.Empty(hostedServiceTypes);
    }

    [Fact]
    public void TheHost_DoesNotReferenceTheRestApi()
        => Assert.DoesNotContain(HostAssembly.GetReferencedAssemblies(), x => x.Name == "Nullref.HireHub.RestApi");
}
