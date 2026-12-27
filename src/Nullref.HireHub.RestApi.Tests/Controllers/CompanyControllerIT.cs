using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.Company.Commands;
using Nullref.HireHub.Services.Core.Features.Company.Models;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>CompanyController: Get/Update, both [HasPermission(ManageCompanySettings)].</summary>
public class CompanyControllerIT : IntegrationTestBase
{
    public CompanyControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(CompanyController.ControllerMainPath);

    #region [ Get ]

    [Fact]
    public async Task Get_WithManageCompanySettingsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ManageCompanySettings)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Get_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ Update ]

    [Fact]
    public async Task Update_WithManageCompanySettingsPermission_ReturnsOk()
    {
        var model = new
        {
            Name = $"Acme {Guid.NewGuid():N}",
            Website = (string?)null,
            RequireOpeningsForJobs = false,
            RequireOpeningsForHires = false,
            GuaranteedOutcomeNotificationEnabled = false,
            ShowOutcomeReasonToCandidates = false,
            LogoUrl = (string?)null,
            PrimaryColorHex = (string?)null,
            Headline = (string?)null,
            CareerSiteDescription = (string?)null,
        };

        var response = await CreatePutRequest(DomainPath, model)
            .WithPermission(PermissionConstants.ManageCompanySettings)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public async Task Update_WithBoardHideClosedAfterDaysOutsideOneTo365_ReturnsBadRequest(int days)
    {
        var model = new { Name = "Acme", BoardHideClosedAfterDays = days };

        var response = await CreatePutRequest(DomainPath, model)
            .WithPermission(PermissionConstants.ManageCompanySettings)
            .SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Update_BoardHideClosedAfterDays_NullMeansNever_AValueIsKept_AndOmittedKeepsTheDefault()
    {
        var sent = new List<UpdateCompanyCommand>();
        _mediator.Setup(x => x.Send(It.IsAny<UpdateCompanyCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<CompanyModel>, CancellationToken>((command, _) => sent.Add((UpdateCompanyCommand)command))
            .ReturnsAsync(Fake.Of<CompanyModel>());

        await AssertOkResponse(await CreatePutRequest(DomainPath, new { Name = "Acme", BoardHideClosedAfterDays = (int?)null })
            .WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client));
        await AssertOkResponse(await CreatePutRequest(DomainPath, new { Name = "Acme", BoardHideClosedAfterDays = 30 })
            .WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client));
        await AssertOkResponse(await CreatePutRequest(DomainPath, new { Name = "Acme" })
            .WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client));

        Assert.Equal(3, sent.Count);
        Assert.Null(sent[0].Model.BoardHideClosedAfterDays);
        Assert.Equal(30, sent[1].Model.BoardHideClosedAfterDays);
        Assert.Equal(14, sent[2].Model.BoardHideClosedAfterDays);
    }

    [Fact]
    public async Task Update_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new { Name = "Acme", RequireOpeningsForJobs = false, RequireOpeningsForHires = false, GuaranteedOutcomeNotificationEnabled = false, ShowOutcomeReasonToCandidates = false };

        var response = await CreatePutRequest(DomainPath, model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Update_WithWrongPermission_ReturnsForbidden()
    {
        var model = new { Name = "Acme", RequireOpeningsForJobs = false, RequireOpeningsForHires = false, GuaranteedOutcomeNotificationEnabled = false, ShowOutcomeReasonToCandidates = false };

        var response = await CreatePutRequest(DomainPath, model)
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion
}
