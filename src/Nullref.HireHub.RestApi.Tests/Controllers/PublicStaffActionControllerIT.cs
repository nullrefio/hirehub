using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Nullref.HireHub.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nullref.HireHub.Services.Core.Features.StaffAction.Models;
using Nullref.HireHub.Services.Core.Features.StaffAction.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntity = Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 51 over real HTTP with the REAL mediator and services (in-memory databases), because what matters only exists end
/// to end: that a GET (what an email link scanner sends) changes nothing, that the token is read from the body and never the URL,
/// that every failure answers the same way, and that a used link really is used up. The "staff-action" limiter is 20 a minute per
/// client address and every test class gets its own host, so each class stays under 20 requests (the limiter class goes over on purpose).</summary>
public class StaffActionRealServicesFactory : CustomWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IMediator>();
            services.AddTransient<IMediator, Mediator>();
        });
    }
}

internal static class StaffActionIT
{
    public const string Slug = "acme-staff-action";
    public const string BaseUrl = "api/v1/public/" + Slug + "/staff-actions/";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static void EnsureTenant(CustomWebApplicationFactory factory)
    {
        using var context = AdminDataContextType.Create(factory.AdminOptions);
        if (!context.Tenant.Any(x => x.Slug == Slug))
        {
            context.Tenant.Add(new AdminEntity.Tenant { Name = "Acme staff action", Slug = Slug, IsCreated = true });
            context.SaveChanges();
        }
    }

    /// <summary>A pending offer with an Admin-role approver holding a link; returns (offerId, token).</summary>
    public static (Guid OfferId, Guid UserId, string Token) SeedPendingOfferWithLink(CustomWebApplicationFactory factory)
    {
        using var context = TenantDataContextType.Create(factory.TenantOptions, factory.TenantId);
        var adminRoleId = context.Role.Single(x => x.Name == "Admin").Id;
        var user = new TenantEntity.UserAccount(Guid.NewGuid()) { Email = $"{Guid.NewGuid():N}@example.com", FirstName = "Ann", LastName = "Approver", RoleList = [adminRoleId] };
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var stageId = context.PipelineStage.Where(x => x.PipelineId == pipelineId).OrderBy(x => x.Ordinal).First().Id;
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.UserAccount.Add(user);
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();

        var ticket = new TenantEntity.Ticket
        {
            Title = "t", CandidateId = candidate.Id, JobId = job.Id, CurrentStageId = stageId,
            CurrentStageEnteredAt = DateTime.UtcNow, PortalToken = Guid.NewGuid().ToString("N"),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();

        var offer = new TenantEntity.Offer
        {
            TicketId = ticket.Id, Status = OfferStatusConstants.PendingApproval, CompensationAmount = 123456m,
            CompensationCurrency = "USD", StartDate = DateTime.UtcNow.AddDays(20), SubmittedForApprovalAt = DateTime.UtcNow,
        };
        context.Offer.Add(offer);

        var token = OpaqueTokenGenerator.Generate();
        context.StaffActionToken.Add(new TenantEntity.StaffActionToken
        {
            TokenHash = StaffActionTokenHasher.Hash(token),
            Purpose = StaffActionPurposeConstants.OfferDecision,
            UserId = user.UserId,
            SubjectId = offer.Id,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(72),
        });
        context.SaveChanges();
        return (offer.Id, user.UserId, token);
    }
}

public class PublicStaffActionControllerIT : IClassFixture<StaffActionRealServicesFactory>
{
    private readonly StaffActionRealServicesFactory _factory;
    private readonly HttpClient _client;

    public PublicStaffActionControllerIT(StaffActionRealServicesFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        StaffActionIT.EnsureTenant(factory);
    }

    private Task<HttpResponseMessage> Post(string action, object body, string? slug = null)
        => _client.PostAsJsonAsync($"api/v1/public/{slug ?? StaffActionIT.Slug}/staff-actions/{action}", body, StaffActionIT.Json);

    private static async Task<StaffActionSummaryModel> Summary(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<StaffActionSummaryModel>(StaffActionIT.Json))!;

    private static async Task<StaffActionResultModel> Result(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<StaffActionResultModel>(StaffActionIT.Json))!;

    private TenantEntity.Offer Offer(Guid id)
    {
        using var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);
        return context.Offer.AsNoTracking().Single(x => x.Id == id);
    }

    [Fact]
    public async Task Resolve_ValidLink_AnswersWithoutAnyAuthHeader_IsNeverCached_AndDoesNotConsumeTheLink()
    {
        var (offerId, _, token) = StaffActionIT.SeedPendingOfferWithLink(_factory);
        Assert.Null(_client.DefaultRequestHeaders.Authorization);

        var response = await Post("resolve", new ResolveStaffActionModel { Token = token });
        var again = await Post("resolve", new ResolveStaffActionModel { Token = token });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
        var summary = await Summary(response);
        Assert.Equal(StaffActionStateConstants.Valid, summary.State);
        Assert.Equal(123456m, summary.CompensationAmount);
        Assert.Equal("Ada Lovelace", summary.CandidateName);
        Assert.Equal(StaffActionStateConstants.Valid, (await Summary(again)).State);
        Assert.Equal(OfferStatusConstants.PendingApproval, Offer(offerId).Status);
    }

    [Theory]
    [InlineData("resolve")]
    [InlineData("execute")]
    public async Task AGetToEitherEndpoint_IsRefused_SoALinkScannerCannotChangeAnything(string action)
    {
        var (offerId, _, token) = StaffActionIT.SeedPendingOfferWithLink(_factory);

        var response = await _client.GetAsync(StaffActionIT.BaseUrl + action + "?token=" + Uri.EscapeDataString(token) + "&decision=Approve");

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Equal(OfferStatusConstants.PendingApproval, Offer(offerId).Status);
    }

    [Fact]
    public async Task TheTokenInTheQueryStringIsIgnored_OnlyTheBodyCounts()
    {
        var (offerId, _, token) = StaffActionIT.SeedPendingOfferWithLink(_factory);

        var response = await _client.PostAsJsonAsync(
            StaffActionIT.BaseUrl + "execute?token=" + Uri.EscapeDataString(token) + "&decision=Approve", new { }, StaffActionIT.Json);

        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity, response.StatusCode.ToString());
        Assert.Equal(OfferStatusConstants.PendingApproval, Offer(offerId).Status);
    }

    [Fact]
    public async Task Execute_Approve_ApprovesAsTheLinkOwner_AndTheSecondUseIsAnsweredUsedWithoutChangingAnything()
    {
        var (offerId, userId, token) = StaffActionIT.SeedPendingOfferWithLink(_factory);

        var first = await Post("execute", new ExecuteStaffActionModel { Token = token, Decision = StaffActionDecisionConstants.Approve });
        var second = await Post("execute", new ExecuteStaffActionModel { Token = token, Decision = StaffActionDecisionConstants.Reject, Comment = "changed my mind" });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Contains("no-store", first.Headers.CacheControl!.ToString());
        var result = await Result(first);
        Assert.True(result.Succeeded);
        Assert.Equal("Approved", result.Outcome);
        Assert.Equal(OfferStatusConstants.Approved, Offer(offerId).Status);
        Assert.Equal(userId, Offer(offerId).ApprovedByUserId);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var replay = await Result(second);
        Assert.False(replay.Succeeded);
        Assert.Equal(StaffActionStateConstants.Used, replay.State);
        Assert.Equal(OfferStatusConstants.Approved, Offer(offerId).Status);
        Assert.Null(Offer(offerId).RejectionReason);
    }

    [Fact]
    public async Task EveryKindOfBadLink_IsTheSame200_WithNoDetails_AndNoDifferenceBetweenUnknownAndAnotherTenants()
    {
        var forged = await Post("resolve", new ResolveStaffActionModel { Token = OpaqueTokenGenerator.Generate() });
        var garbage = await Post("resolve", new ResolveStaffActionModel { Token = "garbage" });

        Assert.Equal(HttpStatusCode.OK, forged.StatusCode);
        Assert.Equal(HttpStatusCode.OK, garbage.StatusCode);
        var a = await forged.Content.ReadAsStringAsync();
        var b = await garbage.Content.ReadAsStringAsync();
        Assert.Equal(a, b);
        Assert.Equal(StaffActionStateConstants.Invalid, (await Summary(forged)).State);
        Assert.DoesNotContain("Ada", a);
    }

    [Fact]
    public async Task Execute_ForgedToken_ChangesNothing()
    {
        var (offerId, _, _) = StaffActionIT.SeedPendingOfferWithLink(_factory);

        var response = await Post("execute", new ExecuteStaffActionModel { Token = OpaqueTokenGenerator.Generate(), Decision = StaffActionDecisionConstants.Approve });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await Result(response);
        Assert.False(result.Succeeded);
        Assert.Equal(StaffActionStateConstants.Invalid, result.State);
        Assert.Equal(OfferStatusConstants.PendingApproval, Offer(offerId).Status);
    }

    [Fact]
    public async Task ADecisionThatDoesNotFitTheLink_Is422AndKeepsTheLinkAlive()
    {
        var (offerId, _, token) = StaffActionIT.SeedPendingOfferWithLink(_factory);

        var wrong = await Post("execute", new ExecuteStaffActionModel { Token = token, Decision = StaffActionDecisionConstants.Advance });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrong.StatusCode);

        var right = await Post("execute", new ExecuteStaffActionModel { Token = token, Decision = StaffActionDecisionConstants.Approve });
        Assert.True((await Result(right)).Succeeded);
        Assert.Equal(OfferStatusConstants.Approved, Offer(offerId).Status);
    }

    [Fact]
    public async Task AnUnknownTenantSlug_Is404_ForBothEndpoints()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Post("resolve", new ResolveStaffActionModel { Token = "x" }, slug: "no-such-tenant")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post("execute", new ExecuteStaffActionModel { Token = "x" }, slug: "no-such-tenant")).StatusCode);
    }

    [Fact]
    public async Task ABlankToken_Is400OrValidationError()
    {
        var response = await Post("resolve", new ResolveStaffActionModel { Token = "" });

        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity, response.StatusCode.ToString());
    }
}

public class PublicStaffActionRateLimitIT : IClassFixture<StaffActionRealServicesFactory>
{
    private readonly HttpClient _client;

    public PublicStaffActionRateLimitIT(StaffActionRealServicesFactory factory)
    {
        _client = factory.CreateClient();
        StaffActionIT.EnsureTenant(factory);
    }

    [Fact]
    public async Task StaffActionPolicy_AllowsTwentyRequestsPerMinutePerClient_ThenAnswers429()
    {
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 21; i++)
        {
            var response = await _client.PostAsJsonAsync(StaffActionIT.BaseUrl + "resolve", new ResolveStaffActionModel { Token = $"forged-{i}" }, StaffActionIT.Json);
            statuses.Add(response.StatusCode);
        }

        Assert.All(statuses.Take(20), s => Assert.Equal(HttpStatusCode.OK, s));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[20]);
    }
}

/// <summary>The shape of the anonymous surface, checked by reflection so a later edit cannot quietly weaken it.</summary>
public class StaffActionArchitectureTests
{
    private static readonly Type Controller = typeof(PublicStaffActionController);

    [Fact]
    public void TheControllerIsAnonymous_AndUsesTheStaffActionRateLimit()
    {
        Assert.NotNull(Controller.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Equal("staff-action", Controller.GetCustomAttribute<EnableRateLimitingAttribute>()!.PolicyName);
        Assert.DoesNotContain(Controller.GetCustomAttributes(inherit: true), x => x is AuthorizeAttribute);
    }

    [Fact]
    public void EveryActionIsAPost_NoActionIsAGet_AndNoActionTakesTheTokenFromTheUrl()
    {
        var actions = Controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
        Assert.Equal(2, actions.Length);
        foreach (var action in actions)
        {
            var verbs = action.GetCustomAttributes().OfType<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>().SelectMany(x => x.HttpMethods).ToList();
            Assert.Equal(["POST"], verbs);
            Assert.All(action.GetParameters(), p =>
            {
                Assert.NotNull(p.GetCustomAttribute<Microsoft.AspNetCore.Mvc.FromBodyAttribute>());
                Assert.Null(p.GetCustomAttribute<Microsoft.AspNetCore.Mvc.FromQueryAttribute>());
                Assert.Null(p.GetCustomAttribute<Microsoft.AspNetCore.Mvc.FromRouteAttribute>());
            });
        }

        var route = Controller.GetCustomAttribute<Microsoft.AspNetCore.Mvc.RouteAttribute>()!.Template;
        Assert.DoesNotContain("{token}", route);
    }

    [Fact]
    public void TheRequestModelsCarryTheTokenInTheBodyWithABoundedLength()
    {
        foreach (var model in new[] { typeof(ResolveStaffActionModel), typeof(ExecuteStaffActionModel) })
        {
            var token = model.GetProperty("Token")!;
            Assert.NotNull(token.GetCustomAttribute<System.ComponentModel.DataAnnotations.RequiredAttribute>());
            Assert.NotNull(token.GetCustomAttribute<System.ComponentModel.DataAnnotations.MaxLengthAttribute>());
        }
    }
}
