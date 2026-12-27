using System.Net;
using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Commands;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Models;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// Chunk 69: the source-spend routes. The mediator is mocked: these check the routes, that both actions need ManageSourceSpend AND ViewRates (stacked, so either one alone is a 403), that the query string and the
/// body reach the mediator, and the coded errors. The grid, the upsert, the matching key and the service's own ViewRates check are covered in Services.Core.Tests.
/// </summary>
public class SourceSpendControllerIT : IntegrationTestBase
{
    public SourceSpendControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(SourceSpendController.ControllerMainPath);

    private static string GridUrl(string from = "2026-05-01", string to = "2026-10-01") => $"{DomainPath}?from={from}&to={to}";

    [Fact]
    public async Task GetList_NeedsManageSourceSpendAndViewRates_AndSendsTheMonths()
    {
        var sent = new List<ListSourceSpendQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListSourceSpendQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<SourceSpendGridModel>, CancellationToken>((query, _) => sent.Add((ListSourceSpendQuery)query))
            .ReturnsAsync(new SourceSpendGridModel { From = new DateOnly(2026, 5, 1), To = new DateOnly(2026, 10, 1) });

        await AssertOkResponse(await CreateGetRequest(GridUrl()).WithPermission(PermissionConstants.ManageSourceSpend, PermissionConstants.ViewRates).SendAsync(_client));
        await AssertForbiddenResponse(await CreateGetRequest(GridUrl()).WithPermission(PermissionConstants.ManageSourceSpend).SendAsync(_client));
        await AssertForbiddenResponse(await CreateGetRequest(GridUrl()).WithPermission(PermissionConstants.ViewRates).SendAsync(_client));
        await AssertForbiddenResponse(await CreateGetRequest(GridUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(GridUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));

        var query = Assert.Single(sent);
        Assert.Equal((new DateOnly(2026, 5, 1), new DateOnly(2026, 10, 1)), (query.From, query.To));
    }

    [Fact]
    public async Task GetList_WithoutFromOrTo_IsABadRequest_BeforeTheService()
    {
        var response = await CreateGetRequest($"{DomainPath}?from=2026-05-01").WithPermission(PermissionConstants.ManageSourceSpend, PermissionConstants.ViewRates).SendAsync(_client);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        _mediator.Verify(x => x.Send(It.IsAny<ListSourceSpendQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Update_BindsTheBody_NeedsBothPermissions_AndReturnsTheCell()
    {
        SaveSourceSpendCommand? sent = null;
        var client = Guid.NewGuid();
        _mediator.Setup(x => x.Send(It.IsAny<SaveSourceSpendCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<SourceSpendCellModel>, CancellationToken>((command, _) => sent = (SaveSourceSpendCommand)command)
            .ReturnsAsync(new SourceSpendCellModel { Id = Guid.NewGuid(), Month = new DateOnly(2026, 10, 1), Amount = 1200m, Currency = "USD" });
        var body = new SaveSourceSpendModel { IntegrationClientId = client, Month = new DateOnly(2026, 10, 1), Amount = 1200m, Currency = "USD", Note = "Spring promo" };

        var ok = await CreatePutRequest(DomainPath, body).WithPermission(PermissionConstants.ManageSourceSpend, PermissionConstants.ViewRates).SendAsync(_client);
        await AssertOkResponse(ok);
        await AssertForbiddenResponse(await CreatePutRequest(DomainPath, body).WithPermission(PermissionConstants.ManageSourceSpend).SendAsync(_client));
        await AssertForbiddenResponse(await CreatePutRequest(DomainPath, body).WithPermission(PermissionConstants.ViewRates).SendAsync(_client));

        Assert.Equal((client, new DateOnly(2026, 10, 1), 1200m, "USD", "Spring promo"), (sent!.Model.IntegrationClientId, sent.Model.Month, sent.Model.Amount, sent.Model.Currency, sent.Model.Note));
        Assert.Null(sent.Model.Source);
        var json = await ok.Content.ReadAsStringAsync();
        Assert.Contains("\"amount\":1200", json);
        Assert.Contains("\"currency\":\"USD\"", json);
    }

    [Fact]
    public async Task Update_AClearedCellIsANullAmount_AndTheCodedErrorsAreMapped()
    {
        SaveSourceSpendCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<SaveSourceSpendCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<SourceSpendCellModel>, CancellationToken>((command, _) => sent = (SaveSourceSpendCommand)command)
            .ReturnsAsync(new SourceSpendCellModel { Month = new DateOnly(2026, 10, 1) });
        var body = new SaveSourceSpendModel { Source = "Indeed", Month = new DateOnly(2026, 10, 1), Amount = null };

        await AssertOkResponse(await CreatePutRequest(DomainPath, body).WithPermission(PermissionConstants.ManageSourceSpend, PermissionConstants.ViewRates).SendAsync(_client));
        Assert.Null(sent!.Model.Amount);
        Assert.Equal("Indeed", sent.Model.Source);

        _mediator.Setup(x => x.Send(It.IsAny<SaveSourceSpendCommand>(), It.IsAny<CancellationToken>())).ThrowsAsync(new Nullref.HireHub.Services.Models.CodedForbiddenException("view_rates_required", "Source spend needs the View Rates permission."));
        var forbidden = await CreatePutRequest(DomainPath, body).WithPermission(PermissionConstants.ManageSourceSpend, PermissionConstants.ViewRates).SendAsync(_client);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Contains("view_rates_required", await forbidden.Content.ReadAsStringAsync());

        _mediator.Setup(x => x.Send(It.IsAny<SaveSourceSpendCommand>(), It.IsAny<CancellationToken>())).ThrowsAsync(new Nullref.Common.ModelBases.Exceptions.EntityNotFoundException("IntegrationClientId"));
        var missing = await CreatePutRequest(DomainPath, body).WithPermission(PermissionConstants.ManageSourceSpend, PermissionConstants.ViewRates).SendAsync(_client);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Update_Unauthenticated_ReturnsUnauthorized()
        => await AssertUnauthorizedResponse(await CreatePutRequest(DomainPath, new SaveSourceSpendModel { Source = "Indeed", Month = new DateOnly(2026, 10, 1) }).WithInvalidAuthorizationHeader().SendAsync(_client));
}
