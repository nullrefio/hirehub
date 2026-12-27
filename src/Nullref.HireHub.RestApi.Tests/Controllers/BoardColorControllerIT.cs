using Nullref.Common.ModelBases.Models;
using Moq;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Commands;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Models;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>BoardColorController (Chunk 52d): the colour settings are readable by anyone who can see the board, every colour-rule action
/// needs ManageCompanySettings, and a bad palette key or a repeated rule id is a 400 before the mediator is reached. IMediator is
/// mocked: this proves routing, the permission attributes, model validation and the colorMode query parameter of the signals endpoint.</summary>
public class BoardColorControllerIT : IntegrationTestBase
{
    public BoardColorControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl RulesPath => BaseUrl().Add(BoardColorController.ControllerMainPath).Add(BoardColorController.ColorRulesPath);
    private static TestUrl SettingsPath => BaseUrl().Add(BoardColorController.ControllerMainPath).Add(BoardColorController.ColorSettingsPath);

    private static object ValidRule => new { SavedViewId = Guid.NewGuid(), ColorKey = "violet" };

    // ---- settings (board readers)

    [Fact]
    public async Task GetColorSettings_WithViewKanbanBoard_ReturnsTheModeLayoutAndRules()
    {
        var ruleId = Guid.NewGuid();
        _mediator.Setup(x => x.Send(It.IsAny<GetSettingsBoardColorRuleQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BoardColorSettingsModel
            {
                ColorMode = BoardCardColorModeConstants.Rules,
                Pills = [BoardCardPillConstants.Offer],
                Rules = [new BoardColorRuleModel { Id = ruleId, SavedViewId = Guid.NewGuid(), SavedViewName = "Offers", ColorKey = "cyan", Ordinal = 0 }],
            });

        var response = await CreateGetRequest(SettingsPath).WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client);

        await AssertOkResponse(response);
        var root = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("Rules", root.GetProperty("colorMode").GetString());
        Assert.Equal("Offer", root.GetProperty("pills")[0].GetString());
        Assert.Equal("cyan", root.GetProperty("rules")[0].GetProperty("colorKey").GetString());
        Assert.Equal(ruleId, root.GetProperty("rules")[0].GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task GetColorSettings_WithoutBoardAccess_ReturnsForbidden()
    {
        var response = await CreateGetRequest(SettingsPath).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client);
        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task GetColorSettings_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(SettingsPath).WithInvalidAuthorizationHeader().SendAsync(_client);
        await AssertUnauthorizedResponse(response);
    }

    // ---- rules (ManageCompanySettings)

    [Fact]
    public async Task ListColorRules_WithManageCompanySettings_ReturnsOk()
    {
        var response = await CreateGetRequest(RulesPath).WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client);
        await AssertOkResponse(response);
    }

    [Theory]
    [InlineData(PermissionConstants.ViewKanbanBoard)]
    [InlineData(PermissionConstants.ManageAutomations)]
    [InlineData(PermissionConstants.ManageJobs)]
    public async Task EveryColorRuleAction_WithoutManageCompanySettings_ReturnsForbidden(PermissionConstants permission)
    {
        var id = Guid.NewGuid();
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await CreateGetRequest(RulesPath).WithPermission(permission).SendAsync(_client)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await CreatePostRequest(RulesPath, ValidRule).WithPermission(permission).SendAsync(_client)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await CreatePutRequest(RulesPath.Add(id), ValidRule).WithPermission(permission).SendAsync(_client)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await CreateDeleteRequest(RulesPath.Add(id)).WithPermission(permission).SendAsync(_client)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await CreatePutRequest(RulesPath.Add("order"), new { RuleIds = new[] { id } }).WithPermission(permission).SendAsync(_client)).StatusCode);
        _mediator.Verify(x => x.Send(It.IsAny<CreateBoardColorRuleCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        _mediator.Verify(x => x.Send(It.IsAny<DeleteBoardColorRuleCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ColorRules_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(RulesPath, ValidRule).WithInvalidAuthorizationHeader().SendAsync(_client);
        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task CreateColorRule_WithManageCompanySettings_PassesTheModelToTheMediator()
    {
        var sent = new List<CreateBoardColorRuleCommand>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateBoardColorRuleCommand>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<BoardColorRuleModel>, CancellationToken>((command, _) => sent.Add((CreateBoardColorRuleCommand)command))
            .ReturnsAsync(Fake.Of<BoardColorRuleModel>());

        var response = await CreatePostRequest(RulesPath, ValidRule).WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal("violet", Assert.Single(sent).Model.ColorKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("magenta")]
    [InlineData("#7c3aed")]
    public async Task CreateAndUpdateColorRule_WithAKeyThatIsNotOnThePalette_ReturnsBadRequest(string key)
    {
        var body = new { SavedViewId = Guid.NewGuid(), ColorKey = key };

        var create = await CreatePostRequest(RulesPath, body).WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client);
        var update = await CreatePutRequest(RulesPath.Add(Guid.NewGuid()), body).WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, create.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, update.StatusCode);
        _mediator.Verify(x => x.Send(It.IsAny<CreateBoardColorRuleCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        _mediator.Verify(x => x.Send(It.IsAny<UpdateBoardColorRuleCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAndDeleteColorRule_WithManageCompanySettings_ReturnOkAndNoContent()
    {
        var response = await CreatePutRequest(RulesPath.Add(Guid.NewGuid()), ValidRule).WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client);
        await AssertOkResponse(response);

        var deleted = await CreateDeleteRequest(RulesPath.Add(Guid.NewGuid())).WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client);
        Assert.Equal(System.Net.HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [Fact]
    public async Task ReorderColorRules_WithManageCompanySettings_PassesTheOrderOn_AndARepeatedIdIsBadRequest()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var sent = new List<ReorderBoardColorRuleCommand>();
        _mediator.Setup(x => x.Send(It.IsAny<ReorderBoardColorRuleCommand>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<ListItemsModel<BoardColorRuleModel>>, CancellationToken>((command, _) => sent.Add((ReorderBoardColorRuleCommand)command))
            .ReturnsAsync(Fake.Of<ListItemsModel<BoardColorRuleModel>>());

        var ok = await CreatePutRequest(RulesPath.Add("order"), new { RuleIds = new[] { b, a } }).WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client);
        var bad = await CreatePutRequest(RulesPath.Add("order"), new { RuleIds = new[] { a, a } }).WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client);

        await AssertOkResponse(ok);
        Assert.Equal([b, a], Assert.Single(sent).Model.RuleIds);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, bad.StatusCode);
    }

    // ---- the signals endpoint's colorMode parameter

    [Fact]
    public async Task GetBoardSignals_PassesTheViewersColourModeOn_AndOmittedMeansTheCompanys()
    {
        var sent = new List<ListSignalsBoardSignalsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListSignalsBoardSignalsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<ListItemsModel<BoardCardSignalsModel>>, CancellationToken>((query, _) => sent.Add((ListSignalsBoardSignalsQuery)query))
            .ReturnsAsync(Fake.Of<ListItemsModel<BoardCardSignalsModel>>());
        var path = BaseUrl().Add(TicketController.ControllerMainPath).Add(TicketController.BoardSignalsPath);

        await AssertOkResponse(await CreateGetRequest(path).WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));
        await AssertOkResponse(await CreateGetRequest($"{path}?colorMode=Rules").WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));

        Assert.Equal(2, sent.Count);
        Assert.Null(sent[0].ColorMode);
        Assert.Equal(BoardCardColorModeConstants.Rules, sent[1].ColorMode);
    }
}
