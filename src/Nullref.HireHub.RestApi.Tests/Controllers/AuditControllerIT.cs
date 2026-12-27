using Moq;
using Nullref.HireHub.Services.Core.Features.Audit.Models;
using Nullref.HireHub.Services.Core.Features.Audit.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// AuditController: one read-only action, [HasPermission(ViewAuditLog)]. Uses mocked IMediator —
/// test arranges fake audit entry data via _mediator.Setup(), calls the endpoint, and verifies
/// the response without hitting real feature services.
/// </summary>
public class AuditControllerIT : IntegrationTestBase
{
    public AuditControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(AuditController.ControllerMainPath);

    #region [ Search ]

    [Fact]
    public async Task Search_WithViewAuditLogPermission_ReturnsOk()
    {
        // Arrange
        var mockResult = Fake.PagedOf<AuditEntryModel>(10, 17);
        _mediator.Setup(x => x.Send(It.IsAny<SearchAuditQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        // Act — note: AuditEntrySearchModel derives from PagingCriteriaModel which requires PageNumber/PageSize
        var response = await CreateGetRequest($"{DomainPath}?pageNumber=1&pageSize=10")
            .WithPermission(PermissionConstants.ViewAuditLog)
            .SendAsync(_client);

        // Assert
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Search_ReturnsTheMachineActorColumns_OfAnIntegrationWrite()
    {
        // Chunk 46d: an entry written under an API token carries the token and the integration client that made it.
        var tokenId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var page = Fake.PagedOf<AuditEntryModel>(1, 1);
        var entry = page.Items.Single();
        entry.ActorApiTokenId = tokenId;
        entry.ActorIntegrationClientId = clientId;
        entry.SubjectType = AuditSubjectTypeConstants.ExternalReference;
        _mediator.Setup(x => x.Send(It.IsAny<SearchAuditQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

        var response = await CreateGetRequest($"{DomainPath}?pageNumber=1&pageSize=10")
            .WithPermission(PermissionConstants.ViewAuditLog)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains($"\"actorApiTokenId\":\"{tokenId}\"", json);
        Assert.Contains($"\"actorIntegrationClientId\":\"{clientId}\"", json);
        Assert.Contains("\"subjectType\":\"ExternalReference\"", json);
    }

    [Fact]
    public async Task Search_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Search_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion
}
