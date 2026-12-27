using System.Net;
using MediatR;
using Moq;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Commands;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// Chunk 62b: the recruiter-target routes. The mediator is mocked: these check the routes, the commands each one sends with its body, that every action needs ManageUsers, and the coded errors (a duplicate row is a 409, a spread
/// row without ViewRates a 403). Effective dating, the ViewRates rule and the audit are the service's and are covered in Services.Core.Tests.
/// </summary>
public class RecruiterTargetControllerIT : IntegrationTestBase
{
    public RecruiterTargetControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(RecruiterTargetController.ControllerMainPath);

    private static RecruiterTargetModel Target(Guid? id = null) => new()
    {
        Id = id ?? Guid.NewGuid(), Metric = RecruiterTargetMetricConstants.Submittals, PerWeek = 10, EffectiveFrom = new DateOnly(2026, 9, 1), Status = RecruiterTargetStatusConstants.InForce,
    };

    [Fact]
    public async Task List_NeedsManageUsers_AndUnauthenticatedIsUnauthorized()
    {
        _mediator.Setup(x => x.Send(It.IsAny<ListRecruiterTargetQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ListItemsModel<RecruiterTargetModel> { Items = [Target()] });

        await AssertOkResponse(await CreateGetRequest(DomainPath).WithPermission(PermissionConstants.ManageUsers).SendAsync(_client));
        await AssertForbiddenResponse(await CreateGetRequest(DomainPath).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));
        await AssertForbiddenResponse(await CreateGetRequest(DomainPath).WithPermission(PermissionConstants.ViewRates).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(DomainPath).WithInvalidAuthorizationHeader().SendAsync(_client));
    }

    [Fact]
    public async Task Create_SendsTheBody_NeedsManageUsers_AndMapsTheCodedErrors()
    {
        CreateRecruiterTargetCommand? sent = null;
        var person = Guid.NewGuid();
        _mediator.Setup(x => x.Send(It.IsAny<CreateRecruiterTargetCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<RecruiterTargetModel>, CancellationToken>((command, _) => sent = (CreateRecruiterTargetCommand)command)
            .ReturnsAsync(Target());
        var body = new SaveRecruiterTargetModel { UserId = person, Metric = RecruiterTargetMetricConstants.Interviews, PerWeek = 6, EffectiveFrom = new DateOnly(2026, 10, 5) };

        await AssertOkResponse(await CreatePostRequest(DomainPath, body).WithPermission(PermissionConstants.ManageUsers).SendAsync(_client));
        await AssertForbiddenResponse(await CreatePostRequest(DomainPath, body).WithPermission(PermissionConstants.ViewRates).SendAsync(_client));
        Assert.Equal((person, RecruiterTargetMetricConstants.Interviews, 6m, new DateOnly(2026, 10, 5)), (sent!.Model.UserId, sent.Model.Metric, sent.Model.PerWeek, sent.Model.EffectiveFrom));

        _mediator.Setup(x => x.Send(It.IsAny<CreateRecruiterTargetCommand>(), It.IsAny<CancellationToken>())).ThrowsAsync(new Nullref.HireHub.Services.Models.ConflictException("target_exists", "There is already a target."));
        var clash = await CreatePostRequest(DomainPath, body).WithPermission(PermissionConstants.ManageUsers).SendAsync(_client);
        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
        Assert.Contains("target_exists", await clash.Content.ReadAsStringAsync());

        _mediator.Setup(x => x.Send(It.IsAny<CreateRecruiterTargetCommand>(), It.IsAny<CancellationToken>())).ThrowsAsync(new Nullref.HireHub.Services.Models.CodedForbiddenException("view_rates_required", "A spread target needs the View Rates permission."));
        var forbidden = await CreatePostRequest(DomainPath, body).WithPermission(PermissionConstants.ManageUsers).SendAsync(_client);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Contains("view_rates_required", await forbidden.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Update_AndDelete_SendTheId_NeedManageUsers_AndAnUnknownRowIsNotFound()
    {
        var id = Guid.NewGuid();
        UpdateRecruiterTargetCommand? updated = null;
        DeleteRecruiterTargetCommand? deleted = null;
        _mediator.Setup(x => x.Send(It.IsAny<UpdateRecruiterTargetCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<RecruiterTargetModel>, CancellationToken>((command, _) => updated = (UpdateRecruiterTargetCommand)command)
            .ReturnsAsync(Target(id));
        _mediator.Setup(x => x.Send(It.IsAny<DeleteRecruiterTargetCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<Unit>, CancellationToken>((command, _) => deleted = (DeleteRecruiterTargetCommand)command)
            .ReturnsAsync(Unit.Value);

        await AssertOkResponse(await CreatePutRequest($"{DomainPath}/{id}", new UpdateRecruiterTargetModel { PerWeek = 12, EffectiveFrom = new DateOnly(2026, 11, 1) }).WithPermission(PermissionConstants.ManageUsers).SendAsync(_client));
        await AssertNoContentResponse(await CreateDeleteRequest($"{DomainPath}/{id}").WithPermission(PermissionConstants.ManageUsers).SendAsync(_client));
        await AssertForbiddenResponse(await CreatePutRequest($"{DomainPath}/{id}", new UpdateRecruiterTargetModel { PerWeek = 12, EffectiveFrom = new DateOnly(2026, 11, 1) }).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));
        await AssertForbiddenResponse(await CreateDeleteRequest($"{DomainPath}/{id}").WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        Assert.Equal((id, 12m), (updated!.Id, updated.Model.PerWeek));
        Assert.Equal(id, deleted!.Id);

        _mediator.Setup(x => x.Send(It.IsAny<DeleteRecruiterTargetCommand>(), It.IsAny<CancellationToken>())).ThrowsAsync(new KeyNotFoundException("Target not found."));
        await AssertNotFoundResponse(await CreateDeleteRequest($"{DomainPath}/{Guid.NewGuid()}").WithPermission(PermissionConstants.ManageUsers).SendAsync(_client));
    }
}
