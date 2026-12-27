using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Routing and permission coverage for the staff read of a candidate's availability (MOBILE-APP-PLAN.md section 6.4): ViewCandidates reads, anyone else is refused, no token is 401. The service itself is
/// covered by Services.Core.Tests (CandidateAvailabilityServiceTests).</summary>
public class CandidateAvailabilityControllerIT : IntegrationTestBase
{
    public CandidateAvailabilityControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(CandidateAvailabilityController.ControllerMainPath);

    [Fact]
    public async Task Get_WithViewCandidatesPermission_ReturnsOk()
    {
        var response = await CreateGetRequest($"{DomainPath}/{Guid.NewGuid()}/{CandidateAvailabilityController.AvailabilityPath}")
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse<CandidateAvailabilityModel>(response);
    }

    [Fact]
    public async Task Get_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest($"{DomainPath}/{Guid.NewGuid()}/{CandidateAvailabilityController.AvailabilityPath}")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath}/{Guid.NewGuid()}/{CandidateAvailabilityController.AvailabilityPath}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }
}
