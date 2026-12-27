namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// DemographicController: Submit/Decline are [HasPermission(EditCandidates)] (an explicit
/// placeholder gate - see the controller's own doc comment), Aggregates is
/// [HasPermission(ViewDemographicAggregates)]. DemographicDataService.Submit/Decline both
/// GetOrCreate a CandidateDemographic row keyed only by the route's candidateId - there is no FK
/// check against a real Candidate row (confirmed by reading DemographicDataService.GetOrCreate),
/// so a random, never-seeded candidateId is a valid happy-path request here.
/// </summary>
public class DemographicControllerIT : IntegrationTestBase
{
    public DemographicControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(DemographicController.ControllerMainPath);

    #region [ Submit ]

    [Fact]
    public async Task Submit_WithEditCandidatesPermission_ReturnsNoContent()
    {
        var candidateId = Guid.NewGuid();
        var model = new { ResponsesJson = "{\"ageRange\":\"25-34\"}" };

        var response = await CreatePostRequest($"{DomainPath}/{candidateId}/{DemographicController.SubmitPath}", model)
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertNoContentResponse(response);
    }

    [Fact]
    public async Task Submit_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new { ResponsesJson = "{}" };

        var response = await CreatePostRequest($"{DomainPath}/{Guid.NewGuid()}/{DemographicController.SubmitPath}", model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Submit_WithWrongPermission_ReturnsForbidden()
    {
        var model = new { ResponsesJson = "{}" };

        var response = await CreatePostRequest($"{DomainPath}/{Guid.NewGuid()}/{DemographicController.SubmitPath}", model)
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ Decline ]

    [Fact]
    public async Task Decline_WithEditCandidatesPermission_ReturnsNoContent()
    {
        var candidateId = Guid.NewGuid();

        var response = await CreatePostRequest($"{DomainPath}/{candidateId}/{DemographicController.DeclinePath}", new { })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertNoContentResponse(response);
    }

    [Fact]
    public async Task Decline_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest($"{DomainPath}/{Guid.NewGuid()}/{DemographicController.DeclinePath}", new { })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Decline_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreatePostRequest($"{DomainPath}/{Guid.NewGuid()}/{DemographicController.DeclinePath}", new { })
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ Aggregates ]

    [Fact]
    public async Task Aggregates_WithViewDemographicAggregatesPermission_ReturnsOk()
    {
        var response = await CreateGetRequest($"{DomainPath}/{DemographicController.AggregatesPath}?groupByKey=ageRange")
            .WithPermission(PermissionConstants.ViewDemographicAggregates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Aggregates_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath}/{DemographicController.AggregatesPath}?groupByKey=ageRange")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Aggregates_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest($"{DomainPath}/{DemographicController.AggregatesPath}?groupByKey=ageRange")
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion
}
