using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Nullref.HireHub.Hosting.Middleware;
using Nullref.HireHub.RestApi.Middleware;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.RestApi.ServiceInstallers;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.RestApi.Tests;

/// <summary>
/// CANDIDATE-HUB-PLAN.md §4 reflection/architecture checks. A controller is anonymous unless it says
/// otherwise (there is no fallback policy), so the candidate routes stay candidate-only only because
/// each candidate controller names the CandidateBearer scheme explicitly. These tests are what stops
/// a future candidate controller forgetting it, and stops a staff controller borrowing it.
/// </summary>
public class CandidateHubArchitectureTests
{
    // "api/v{version:apiVersion}/candidate" followed by the end or a "/", so the staff "candidates" API is not matched.
    private static readonly Regex CandidateRoute = new(@"^/?api/v\{version:apiVersion\}/candidate(/|$)", RegexOptions.IgnoreCase);

    private static IEnumerable<Type> Controllers()
        => typeof(ApiControllerBase).Assembly.GetTypes()
            .Where(x => !x.IsAbstract && typeof(ControllerBase).IsAssignableFrom(x));

    private static IEnumerable<string> RouteTemplates(Type controller)
        => controller.GetCustomAttributes<RouteAttribute>(inherit: true).Select(x => x.Template);

    private static bool IsCandidateController(Type controller)
        => RouteTemplates(controller).Any(x => CandidateRoute.IsMatch(x));

    private static IEnumerable<AuthorizeAttribute> AuthorizeAttributes(Type controller)
        => controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true)
            .Concat(controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .SelectMany(x => x.GetCustomAttributes<AuthorizeAttribute>(inherit: true)));

    [Fact]
    public void ThereIsAtLeastOneCandidateController()
        => Assert.Contains(typeof(CandidateHubController), Controllers().Where(IsCandidateController));

    [Fact]
    public void TheStaffCandidatesApiIsNotACandidateHubRoute()
        => Assert.False(IsCandidateController(typeof(CandidateController)));

    [Fact]
    public void EveryControllerUnderTheCandidateRoute_AuthorizesWithExactlyTheCandidateBearerScheme()
    {
        foreach (var controller in Controllers().Where(IsCandidateController))
        {
            var classLevel = controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true).ToList();
            var authorize = Assert.Single(classLevel);
            Assert.True(
                authorize.AuthenticationSchemes == CandidateAuthDefaults.Scheme,
                $"{controller.Name} must carry [Authorize(AuthenticationSchemes = \"{CandidateAuthDefaults.Scheme}\")] on the class.");
            Assert.Null(authorize.Policy);
            Assert.Null(authorize.Roles);

            Assert.DoesNotContain(controller.GetCustomAttributes(inherit: true), x => x is AllowAnonymousAttribute);
            foreach (var action in controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
                Assert.DoesNotContain(action.GetCustomAttributes(inherit: true), x => x is AllowAnonymousAttribute);
        }
    }

    [Fact]
    public void NoOtherControllerMentionsTheCandidateBearerScheme()
    {
        var offenders = Controllers()
            .Where(x => !IsCandidateController(x))
            .Where(x => AuthorizeAttributes(x).Any(a => (a.AuthenticationSchemes ?? string.Empty)
                .Split(',', StringSplitOptions.TrimEntries)
                .Contains(CandidateAuthDefaults.Scheme)))
            .Select(x => x.Name)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void NoActionOnAStaffControllerUsesAnAbsoluteRouteUnderTheCandidatePrefix()
    {
        // A "~/api/v{version}/candidate/..." action template on a staff controller would sit under the
        // candidate prefix (and CandidateContextMiddleware) without being a candidate controller.
        var offenders = Controllers()
            .Where(x => !IsCandidateController(x))
            .SelectMany(x => x.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>(inherit: true))
                .Select(a => a.Template)
                .Where(t => t != null && t.StartsWith("~/", StringComparison.Ordinal) && CandidateRoute.IsMatch(t[2..]))
                .Select(_ => x.Name))
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void CandidateContextMiddlewarePrefix_CoversEveryCandidateControllerRoute()
    {
        foreach (var controller in Controllers().Where(IsCandidateController))
        foreach (var template in RouteTemplates(controller))
        {
            var path = "/" + template.TrimStart('/').Replace("v{version:apiVersion}", "v1");
            Assert.StartsWith(CandidateContextMiddleware.RoutePrefix, path, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>The portal contract is what the Angular portal page and its spec depend on. Extracting
    /// the shared status builder for the candidate hub must not add, remove or rename a property.</summary>
    [Fact]
    public void PublicTicketStatusModel_KeepsExactlyItsPortalProperties()
    {
        var properties = typeof(PublicTicketStatusModel).GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Select(x => x.Name)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            ["CompanyLogoUrl", "CompanyName", "CompanyPrimaryColorHex", "ContactEmail", "ContactName", "JobTitle", "OutcomeReasonName", "StageKind", "StageLabel"],
            properties);
    }
}
