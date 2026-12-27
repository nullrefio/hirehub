using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.Company.Commands;
using Nullref.HireHub.Services.Core.Features.Company.Models;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 52d on CompanyController.Update: the board colour mode and pill layout are validated at the boundary (at most 3 distinct
/// known pills, a known mode) and reach the service as sent; omitting them means the defaults.</summary>
public class CompanyBoardColourIT : IntegrationTestBase
{
    public CompanyBoardColourIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add("company");

    private async Task<HttpResponseMessage> Put(object body)
        => await CreatePutRequest(DomainPath, body).WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client);

    [Fact]
    public async Task Update_WithAModeAndUpToThreePills_ReturnsOk_AndPassesThemOn()
    {
        var sent = new List<UpdateCompanyCommand>();
        _mediator.Setup(x => x.Send(It.IsAny<UpdateCompanyCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<CompanyModel>, CancellationToken>((command, _) => sent.Add((UpdateCompanyCommand)command))
            .ReturnsAsync(Fake.Of<CompanyModel>());

        await AssertOkResponse(await Put(new { Name = "Acme", BoardCardColorMode = "Rules", BoardCardPills = new[] { "Offer", "Blocked", "Tags" } }));
        await AssertOkResponse(await Put(new { Name = "Acme" }));

        Assert.Equal(BoardCardColorModeConstants.Rules, sent[0].Model.BoardCardColorMode);
        Assert.Equal([BoardCardPillConstants.Offer, BoardCardPillConstants.Blocked, BoardCardPillConstants.Tags], sent[0].Model.BoardCardPills);
        Assert.Equal(BoardCardColorModeConstants.StageTime, sent[1].Model.BoardCardColorMode);
        Assert.Null(sent[1].Model.BoardCardPills);
    }

    [Fact]
    public async Task Update_WithFourPills_ReturnsBadRequest()
    {
        var response = await Put(new { Name = "Acme", BoardCardPills = new[] { "Offer", "Blocked", "Tags", "Shift" } });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Update_WithADuplicatePill_ReturnsBadRequest()
    {
        var response = await Put(new { Name = "Acme", BoardCardPills = new[] { "Offer", "Offer" } });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Update_WithAnUnknownModeOrPill_ReturnsBadRequest()
    {
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await Put(new { Name = "Acme", BoardCardColorMode = 42 })).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await Put(new { Name = "Acme", BoardCardPills = new[] { 99 } })).StatusCode);
    }
}
