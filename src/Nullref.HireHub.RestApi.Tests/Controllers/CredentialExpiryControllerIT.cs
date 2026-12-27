using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Commands;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 53b: the credential expiry radar. The radar read needs ViewCandidates, the reminder (which contacts the candidate) EditCandidates; the query string reaches the service.</summary>
public class CredentialExpiryControllerIT : IntegrationTestBase
{
    public CredentialExpiryControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(CredentialExpiryController.ControllerMainPath);

    [Fact]
    public async Task GetExpiring_WithViewCandidates_ReturnsOk_AndDefaultsToNinetyDays()
    {
        var sent = new List<GetExpiringCredentialExpiryRadarQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetExpiringCredentialExpiryRadarQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<CredentialExpiryRadarModel>, CancellationToken>((query, _) => sent.Add((GetExpiringCredentialExpiryRadarQuery)query))
            .ReturnsAsync(new CredentialExpiryRadarModel());

        var response = await CreateGetRequest(DomainPath.Add(CredentialExpiryController.ExpiringPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent);
        Assert.Equal(90, query.Days);
        Assert.Null(query.RecruiterUserId);
    }

    [Fact]
    public async Task GetExpiring_PassesTheDaysAndTheRecruiterOn()
    {
        var sent = new List<GetExpiringCredentialExpiryRadarQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetExpiringCredentialExpiryRadarQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<CredentialExpiryRadarModel>, CancellationToken>((query, _) => sent.Add((GetExpiringCredentialExpiryRadarQuery)query))
            .ReturnsAsync(new CredentialExpiryRadarModel());
        var recruiter = Guid.NewGuid();

        await AssertOkResponse(await CreateGetRequest($"{DomainPath.Add(CredentialExpiryController.ExpiringPath)}?days=30&recruiterUserId={recruiter}")
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client));

        var query = Assert.Single(sent);
        Assert.Equal(30, query.Days);
        Assert.Equal(recruiter, query.RecruiterUserId);
    }

    [Fact]
    public async Task GetExpiring_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath.Add(CredentialExpiryController.ExpiringPath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<GetExpiringCredentialExpiryRadarQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetExpiring_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(CredentialExpiryController.ExpiringPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task SendRenewalReminder_WithEditCandidates_ReturnsOk_AndSendsTheCommandWithTheCredentialId()
    {
        var credentialId = Guid.NewGuid();
        SendRenewalReminderCredentialExpiryCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<SendRenewalReminderCredentialExpiryCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<RenewalReminderResultModel>, CancellationToken>((command, _) => sent = (SendRenewalReminderCredentialExpiryCommand)command)
            .ReturnsAsync(Fake.Of<RenewalReminderResultModel>());

        var response = await CreatePostRequest(DomainPath.Add(credentialId).Add(CredentialExpiryController.RenewalReminderPath), new { })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.NotNull(sent);
        Assert.Equal(credentialId, sent!.CredentialId);
    }

    [Fact]
    public async Task SendRenewalReminder_WithViewCandidatesOnly_ReturnsForbidden_AndSendsNothing()
    {
        var response = await CreatePostRequest(DomainPath.Add(Guid.NewGuid()).Add(CredentialExpiryController.RenewalReminderPath), new { })
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<SendRenewalReminderCredentialExpiryCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendRenewalReminder_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(DomainPath.Add(Guid.NewGuid()).Add(CredentialExpiryController.RenewalReminderPath), new { })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetExpiring_CarriesTheGpAtRiskFields_AndTheirEmptyForm_WithoutViewRates()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetExpiringCredentialExpiryRadarQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CredentialExpiryRadarModel { GpAtRiskAvailable = false, Items = [new ExpiringCredentialModel { Name = "Pat Nurse", CredentialType = "BLS" }] });

        var response = await CreateGetRequest(DomainPath.Add(CredentialExpiryController.ExpiringPath)).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client);

        await AssertOkResponse(response);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"gpAtRiskAvailable\":false", body);
        Assert.Contains("\"gpAtRisk\":null", body);
        Assert.Contains("\"totalGpAtRisk\":null", body);
    }
}
