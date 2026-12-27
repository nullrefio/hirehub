using System.Reflection;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Hosting.Controllers;
using Nullref.HireHub.IntegrationApi.Controllers;
using Nullref.HireHub.Services.Core.Features.Chat.Services;
using Nullref.HireHub.Services.Core.Features.Demographic.Services;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Services;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;
using DemographicDataContextType = Nullref.HireHub.DataStorage.DemographicDataContext.DemographicDataContext;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>
/// INTEGRATION-API-SPEC.md section 8 architecture tests. The IntegrationApi is machine-to-machine only, and
/// its safety rests on structure rather than on each action remembering: every controller names the ApiToken
/// scheme, no other authentication scheme exists in the process, and the host has no CORS, no background
/// services and no route to the demographic (EEO) store.
/// </summary>
public class ArchitectureTests(IntegrationApiFactory factory) : IClassFixture<IntegrationApiFactory>
{
    private static IEnumerable<Type> Controllers()
        => typeof(IntegrationControllerBase).Assembly.GetTypes()
            .Where(x => !x.IsAbstract && typeof(ControllerBase).IsAssignableFrom(x));

    private static IEnumerable<MethodInfo> PublicMethods(Type controller)
        => controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);

    /// <summary>Every action name starts with a DefaultApiResponses verb (Get, Create, Update, Upsert, Delete, Upload, Execute, Queue) or ends in Accepted, so the shared convention documents its responses and no action needs [ProducesResponseType].</summary>
    [Fact]
    public void EveryAction_IsNamedForTheDefaultApiResponsesConvention()
        => DefaultApiResponses.CheckControllerActions(typeof(IntegrationControllerBase).Assembly);

    [Fact]
    public void ThereAreControllers_AndPingIsOne()
    {
        Assert.Contains(typeof(PingController), Controllers());
        Assert.All(Controllers(), x => Assert.True(typeof(IntegrationControllerBase).IsAssignableFrom(x), $"{x.Name} must derive from IntegrationControllerBase."));
    }

    [Fact]
    public void EveryController_AuthorizesWithExactlyTheApiTokenScheme_AtClassLevel()
    {
        foreach (var controller in Controllers())
        {
            var authorize = Assert.Single(controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true));
            Assert.True(
                authorize.AuthenticationSchemes == ApiTokenAuthDefaults.Scheme,
                $"{controller.Name} must carry [Authorize(AuthenticationSchemes = \"{ApiTokenAuthDefaults.Scheme}\")] on the class.");
            Assert.Null(authorize.Policy);
            Assert.Null(authorize.Roles);
        }
    }

    [Fact]
    public void EveryController_IsUnderThePerClientRateLimit_AndOnlyTheResumeUploadUsesTheUploadLimit_AndNothingOptsOut()
    {
        foreach (var controller in Controllers())
        {
            var limit = Assert.Single(controller.GetCustomAttributes<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>(inherit: true));
            Assert.Equal("integration", limit.PolicyName);
            Assert.Empty(controller.GetCustomAttributes<Microsoft.AspNetCore.RateLimiting.DisableRateLimitingAttribute>(inherit: true));

            foreach (var action in PublicMethods(controller))
            {
                Assert.Empty(action.GetCustomAttributes<Microsoft.AspNetCore.RateLimiting.DisableRateLimitingAttribute>(inherit: true));
                var actionLimit = action.GetCustomAttribute<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>(inherit: true);
                if (actionLimit != null)
                {
                    Assert.Equal(typeof(CandidateController), controller);
                    Assert.Equal(nameof(CandidateController.ExecuteUploadResumeBatch), action.Name);
                    Assert.Equal("integration-upload", actionLimit.PolicyName);
                }
            }
        }

        Assert.NotNull(typeof(CandidateController).GetMethod(nameof(CandidateController.ExecuteUploadResumeBatch))!.GetCustomAttribute<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>());
    }

    [Fact]
    public void NoControllerOrAction_IsAnonymous_OrUsesAStaffPermissionOrAPolicy()
    {
        foreach (var controller in Controllers())
        {
            var attributes = controller.GetCustomAttributes(inherit: true)
                .Concat(PublicMethods(controller).SelectMany(x => x.GetCustomAttributes(inherit: true)))
                .ToList();

            Assert.DoesNotContain(attributes, x => x is AllowAnonymousAttribute);
            // Staff permission filters ([HasPermission], [HasJobPermission], ...) live in the RestApi and
            // could never pass for a machine caller; none of them may be borrowed here.
            Assert.DoesNotContain(attributes, x => x.GetType().Name.StartsWith("Has", StringComparison.Ordinal));
            Assert.All(PublicMethods(controller).SelectMany(x => x.GetCustomAttributes<AuthorizeAttribute>(inherit: true)), a =>
            {
                Assert.Null(a.Policy);
                Assert.Null(a.Roles);
                Assert.True(string.IsNullOrEmpty(a.AuthenticationSchemes) || a.AuthenticationSchemes == ApiTokenAuthDefaults.Scheme);
            });
        }
    }

    [Fact]
    public void EveryRoute_IsUnderTheApiPrefixTheTokenMiddlewareGuards()
    {
        foreach (var controller in Controllers())
        {
            var templates = controller.GetCustomAttributes<RouteAttribute>(inherit: true).Select(x => x.Template)
                .Concat(PublicMethods(controller).SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>(inherit: true))
                    .Select(a => a.Template)
                    .Where(t => t != null && t.StartsWith("~/", StringComparison.Ordinal))
                    .Select(t => t![2..]))
                .ToList();

            Assert.NotEmpty(templates);
            Assert.All(templates, t => Assert.StartsWith("api/", t.TrimStart('/'), StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void EveryIntegrationDataService_TakesTheCallerFromTheClientContext_NeverFromARequestParameter()
    {
        // Chunk 46c tenant/client isolation by structure: the services behind /jobs and /postings read the caller from the
        // per-request IIntegrationClientContextService (filled by the middleware from the token), so no model or route
        // value can name another client. /company is tenant-wide public data and needs no client.
        var services = new[] { typeof(IntegrationJobService), typeof(IntegrationPostingService), typeof(IntegrationCandidateService), typeof(IntegrationApplicationService), typeof(IntegrationUserService), typeof(IntegrationAssignmentService) };

        foreach (var service in services)
        {
            var constructor = Assert.Single(service.GetConstructors());
            Assert.Contains(constructor.GetParameters(), p => p.ParameterType == typeof(IIntegrationClientContextService));
        }

        var models = new[] { typeof(UpsertIntegrationJobModel), typeof(ListIntegrationJobsModel), typeof(ListIntegrationPostingsModel), typeof(IntegrationJobModel),
            typeof(UpsertIntegrationCandidateModel), typeof(IntegrationCandidateModel), typeof(UploadIntegrationCandidateResumeModel),
            typeof(BatchUpsertIntegrationCandidatesModel), typeof(BatchIntegrationCandidateItemModel), typeof(IntegrationCandidateActionBatchModel), typeof(IntegrationCandidateActionItemModel),
            typeof(UploadIntegrationCandidateResumesModel), typeof(UploadIntegrationCandidateResumeItemModel), typeof(IntegrationCandidateBatchResultModel), typeof(IntegrationCandidateBatchItemResultModel),
            typeof(BatchIntegrationUserItemModel), typeof(IntegrationUserActionBatchModel), typeof(IntegrationUserActionItemModel), typeof(IntegrationUserBatchResultModel), typeof(IntegrationUserBatchItemResultModel),
            typeof(IntegrationApplicationWithdrawBatchModel), typeof(IntegrationApplicationWithdrawItemModel),
            typeof(UpsertIntegrationApplicationModel), typeof(IntegrationApplicationModel), typeof(ListIntegrationApplicationsModel), typeof(WithdrawIntegrationApplicationModel),
            typeof(UpsertIntegrationUserModel), typeof(IntegrationUserModel), typeof(ListIntegrationUsersModel), typeof(BatchUpsertIntegrationUsersModel),
            typeof(BatchUpsertIntegrationJobsModel), typeof(BatchIntegrationJobItemModel), typeof(IntegrationJobBatchResultModel), typeof(IntegrationJobBatchItemResultModel),
            typeof(BatchUpsertIntegrationApplicationsModel), typeof(BatchIntegrationApplicationItemModel), typeof(IntegrationApplicationBatchResultModel), typeof(IntegrationApplicationBatchItemResultModel),
            typeof(IntegrationAssignmentModel), typeof(ListIntegrationAssignmentsModel) };
        Assert.All(models, m => Assert.DoesNotContain(m.GetProperties(), p => p.Name.Contains("ClientId", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void CandidatesAreReachedOnlyThroughTheClientsOwnExternalReference_AndNoAutomationIsWired()
    {
        // Chunk 46d: the service has no way to read a candidate by HireHub id from a request, and no automation trigger.
        // Every single-candidate call is keyed by the client's externalId; the batch calls (UpsertBatch, UnlinkBatch, UploadResumeBatch, BeginBatch) carry their own externalIds inside the model or collection.
        var methods = typeof(IIntegrationCandidateService).GetMethods().Where(m => !m.Name.EndsWith("Batch", StringComparison.Ordinal));
        Assert.All(methods, m => Assert.Equal(typeof(string), m.GetParameters()[0].ParameterType));
        Assert.All(typeof(IIntegrationCandidateService).GetMethods().Where(m => m.Name.EndsWith("Batch", StringComparison.Ordinal)),
            m => Assert.DoesNotContain(m.GetParameters(), p => p.ParameterType == typeof(Guid)));   // no batch call names a HireHub candidate id
        Assert.DoesNotContain(typeof(IntegrationCandidateService).GetConstructors().Single().GetParameters(),
            p => p.ParameterType.Name.Contains("Automation", StringComparison.Ordinal));
    }

    [Fact]
    public void UsersAreReachedOnlyThroughTheClientsOwnExternalId_AndNoAutomationIsWired()
    {
        // M20: every single-user call is keyed by the client's own externalId (never a HireHub user id); only the list and the batch calls (UpsertBatch, DeactivateBatch,
        // ReactivateBatch, SendInviteBatch: their models carry the externalIds) are not.
        var keyed = typeof(IIntegrationUserService).GetMethods().Where(m => m.Name != nameof(IIntegrationUserService.List) && !m.Name.EndsWith("Batch", StringComparison.Ordinal));
        Assert.All(keyed, m => Assert.Equal(typeof(string), m.GetParameters()[0].ParameterType));
        Assert.DoesNotContain(typeof(IntegrationUserService).GetConstructors().Single().GetParameters(),
            p => p.ParameterType.Name.Contains("Automation", StringComparison.Ordinal));
    }

    [Fact]
    public void ApplicationsAreReachedOnlyThroughTheClientsOwnExternalId_AndNoAutomationIsWired()
    {
        // Chunk 46e: every single-application call is keyed by the client's own externalId (never a HireHub ticket id), and the
        // service has no automation trigger of its own (its ticket service is only asked to move a stage as an automation-originated
        // move, and AutomationTriggerService refuses integration tickets besides: see the Services.Core.Tests).
        var keyed = typeof(IIntegrationApplicationService).GetMethods().Where(m => m.Name != nameof(IIntegrationApplicationService.List) && !m.Name.EndsWith("Batch", StringComparison.Ordinal));
        Assert.All(keyed, m => Assert.Equal(typeof(string), m.GetParameters()[0].ParameterType));
        Assert.DoesNotContain(typeof(IntegrationApplicationService).GetConstructors().Single().GetParameters(),
            p => p.ParameterType.Name.Contains("Automation", StringComparison.Ordinal));
    }

    [Fact]
    public void ApplicationsController_HasNoDeleteRoute_AndWithdrawIsABatchPost()
    {
        var methods = PublicMethods(typeof(ApplicationController)).SelectMany(x => x.GetCustomAttributes<HttpMethodAttribute>()).ToList();
        Assert.DoesNotContain(methods, a => a.HttpMethods.Contains("DELETE"));
        Assert.Contains(methods, a => a.HttpMethods.Contains("POST") && a.Template!.EndsWith(":withdraw", StringComparison.Ordinal));
        Assert.Contains(methods, a => a.HttpMethods.Contains("POST") && a.Template!.EndsWith(":batch", StringComparison.Ordinal));
    }

    [Fact]
    public void AssignmentsAreReadOnly_ListOnly_AndNeverExposeRatesOrFacility()
    {
        // Chunk 54a: the only assignment call is the client's own feed, no write route exists, and the public model has no pay, bill, margin, facility, shift or reason member at all.
        Assert.Equal([nameof(IIntegrationAssignmentService.List)], typeof(IIntegrationAssignmentService).GetMethods().Select(m => m.Name));
        var methods = PublicMethods(typeof(AssignmentController)).SelectMany(x => x.GetCustomAttributes<HttpMethodAttribute>()).ToList();
        Assert.All(methods, a => Assert.Equal("GET", Assert.Single(a.HttpMethods)));
        Assert.DoesNotContain(typeof(IntegrationAssignmentModel).GetProperties(),
            p => new[] { "Rate", "Margin", "Facility", "Shift", "Reason" }.Any(word => p.Name.Contains(word, StringComparison.OrdinalIgnoreCase)));
        Assert.DoesNotContain(typeof(IntegrationAssignmentService).GetConstructors().Single().GetParameters(),
            p => p.ParameterType.Name.Contains("Automation", StringComparison.Ordinal));
    }

    [Fact]
    public void JobsController_HasNoDeleteRoute()
    {
        Assert.DoesNotContain(PublicMethods(typeof(JobController)).SelectMany(x => x.GetCustomAttributes<HttpMethodAttribute>()), a => a.HttpMethods.Contains("DELETE"));
    }

    [Fact]
    public void EveryWriteRoute_IsABatchPost_ThereIsNoPutPatchOrDelete_AndNoPostIsKeyedByAnIdInTheRoute()
    {
        // The Integration API is batch-only for writes (a single item is a batch of one): every write is a POST to a collection-level
        // custom method (collection:verb, an absolute template), and nothing is written by a PUT, PATCH or DELETE or by a route that carries an id.
        var allowedVerbs = new[] { ":batch", ":unlink", ":resumes", ":withdraw", ":deactivate", ":reactivate", ":invite" };

        foreach (var controller in Controllers())
        {
            foreach (var attribute in PublicMethods(controller).SelectMany(x => x.GetCustomAttributes<HttpMethodAttribute>(inherit: true)))
            {
                Assert.DoesNotContain(attribute.HttpMethods, x => x is "PUT" or "PATCH" or "DELETE");
                if (attribute.HttpMethods.Contains("POST"))
                {
                    Assert.Contains(allowedVerbs, v => attribute.Template!.EndsWith(v, StringComparison.Ordinal));
                    Assert.DoesNotContain("{", attribute.Template![(attribute.Template.LastIndexOf('/') + 1)..], StringComparison.Ordinal);
                }
            }
        }
    }

    [Fact]
    public async Task OnlyTheApiTokenSchemeIsRegistered_AndItIsTheDefault()
    {
        var provider = factory.Services.GetRequiredService<IAuthenticationSchemeProvider>();

        var schemes = (await provider.GetAllSchemesAsync()).Select(x => x.Name).ToList();
        Assert.Equal([ApiTokenAuthDefaults.Scheme], schemes);
        Assert.DoesNotContain(schemes, x => x is "Bearer" or "CandidateBearer");

        Assert.Equal(ApiTokenAuthDefaults.Scheme, (await provider.GetDefaultAuthenticateSchemeAsync())!.Name);
        Assert.Equal(ApiTokenAuthDefaults.Scheme, (await provider.GetDefaultChallengeSchemeAsync())!.Name);
        Assert.Equal(ApiTokenAuthDefaults.Scheme, (await provider.GetDefaultForbidSchemeAsync())!.Name);
        Assert.Equal(ApiTokenAuthDefaults.Scheme, (await provider.GetDefaultSignInSchemeAsync())!.Name);
    }

    [Fact]
    public void NoCorsPolicyIsConfigured()
    {
        // AddControllers() always registers the CORS *services* (ICorsService), so "no CORS" can only mean
        // that no policy exists and no CORS middleware is in the pipeline (Program.cs has no AddCors options
        // and no UseCors); the request-level check is in HostEndpointTests.
        var options = factory.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<CorsOptions>>().Value;

        Assert.Null(options.GetPolicy(options.DefaultPolicyName));
    }

    [Fact]
    public void NoHireHubHostedServiceIsRegistered()
    {
        // The generic web host registers its own hosted service; only HireHub's would be a violation.
        var hireHubServices = factory.Services.GetServices<IHostedService>()
            .Where(x => x.GetType().Namespace?.StartsWith("Nullref.HireHub", StringComparison.Ordinal) == true)
            .Select(x => x.GetType().Name)
            .ToList();

        Assert.Empty(hireHubServices);
    }

    [Fact]
    public void ChatNotificationsAreInertHere_BecauseNothingDrainsTheQueue()
    {
        // Services.Core's chat services are registered in this host too (Hosting.AddHireHubChat, so the container builds), but the
        // worker that posts to Slack / Teams exists only in the RestApi. The queue therefore refuses every post, so a service that
        // happens to publish a chat event here can neither fill memory nor call out.
        var queue = factory.Services.GetRequiredService<IChatDeliveryQueue>();

        Assert.False(queue.IsConsumerRunning);
        Assert.False(queue.TryEnqueue(new ChatDelivery(Guid.NewGuid(), Guid.NewGuid(), "{}")));
    }

    [Fact]
    public void NoControllerReachesTheDemographicData()
    {
        // The host registers the same services as the RestApi (so DI validation passes), which includes the
        // demographic context; the guarantee that the machine API never touches EEO data is THIS test.
        using var scope = factory.Services.CreateScope();
        var provider = scope.ServiceProvider;

        var forbidden = new HashSet<Type> { typeof(IDemographicDataService), typeof(DemographicDataService), typeof(DemographicDataContextType) };

        foreach (var controller in Controllers())
        {
            var seen = new HashSet<Type>();
            var queue = new Queue<Type>();
            queue.Enqueue(controller);

            while (queue.Count > 0)
            {
                var type = queue.Dequeue();
                if (!seen.Add(type))
                    continue;

                Assert.DoesNotContain(type, forbidden);

                var constructor = type.GetConstructors().OrderByDescending(x => x.GetParameters().Length).FirstOrDefault();
                if (constructor == null)
                    continue;

                foreach (var parameter in constructor.GetParameters().Select(x => x.ParameterType))
                {
                    Assert.DoesNotContain(parameter, forbidden);
                    if (parameter.Namespace?.StartsWith("Nullref.HireHub", StringComparison.Ordinal) != true)
                        continue;

                    // An unresolvable dependency is itself a failure here: a controller must be constructible.
                    var implementation = parameter.IsInterface || parameter.IsAbstract
                        ? provider.GetRequiredService(parameter).GetType()
                        : parameter;
                    queue.Enqueue(implementation);
                }
            }

            // ...and the controller really can be built by the host's own container.
            ActivatorUtilities.CreateInstance(provider, controller);
        }
    }
}
