using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 53c: a candidate's licence map. Reading needs ViewCandidates (the permission of the profile it appears on); the candidate id in the route reaches the service.</summary>
public class CandidateLicenceStateControllerIT : IntegrationTestBase
{
    public CandidateLicenceStateControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath(Guid candidateId) => BaseUrl().Add(CandidateLicenceStateController.ControllerMainPath).Add(candidateId).Add(CandidateLicenceStateController.LicenceStatesPath);

    [Fact]
    public async Task Get_WithViewCandidates_ReturnsOk_AndAsksForThatCandidate()
    {
        var candidateId = Guid.NewGuid();
        var sent = new List<GetForCandidateLicenceStateQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetForCandidateLicenceStateQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<CandidateLicenceStatesModel>, CancellationToken>((query, _) => sent.Add((GetForCandidateLicenceStateQuery)query))
            .ReturnsAsync(new CandidateLicenceStatesModel());

        var response = await CreateGetRequest(DomainPath(candidateId))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(candidateId, Assert.Single(sent).CandidateId);
    }

    [Fact]
    public async Task Get_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<GetForCandidateLicenceStateQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath(Guid.NewGuid()))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }
}
