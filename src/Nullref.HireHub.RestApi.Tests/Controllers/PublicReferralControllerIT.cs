using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.Referral.Commands;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntity = Nullref.HireHub.DataStorage.AdminDataContext.Entity;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// PublicReferralController (M17) — the anonymous "this referral link was opened" signal: [AllowAnonymous], no auth header at all, always 204 whatever the code is (the mediator, not the controller, decides
/// whether it means anything), and the code reaches the command exactly as sent.
/// </summary>
public class PublicReferralControllerIT : IntegrationTestBase
{
    private const string ValidSlug = "acme-test";

    public PublicReferralControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
        using var context = AdminDataContextType.Create(_factory.AdminOptions);
        if (!context.Tenant.Any(x => x.Slug == ValidSlug))
        {
            context.Tenant.Add(new AdminEntity.Tenant { Name = "Acme Test Co", Slug = ValidSlug, IsCreated = true });
            context.SaveChanges();
        }
    }

    private static TestUrl OpenedPath(string code) => BaseUrl()
        .Add(PublicReferralController.PublicPath)
        .Add(ValidSlug)
        .Add(PublicReferralController.ControllerMainPath)
        .Add(code)
        .Add("opened");

    [Theory]
    [InlineData("ABCDEFGHJKLM")]
    [InlineData("abcdefghjklm")]
    [InlineData("nonsense")]
    public async Task Opened_IsAlways204_WhateverTheCode_AndTheCodeReachesTheCommandAsSent(string code)
    {
        RecordOpenedPublicReferralCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<RecordOpenedPublicReferralCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<Unit>, CancellationToken>((command, _) => sent = (RecordOpenedPublicReferralCommand)command)
            .ReturnsAsync(Unit.Value);

        var response = await CreatePostRequest(OpenedPath(code).ToString(), new { }).SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.NoContent, response.StatusCode);
        Assert.NotNull(sent);
        Assert.Equal(code, sent!.Code);
    }

    [Fact]
    public async Task Opened_AnOverlongCode_IsRejectedBeforeAnyWork()
    {
        var response = await CreatePostRequest(OpenedPath(new string('A', 100)).ToString(), new { }).SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
        _mediator.Verify(x => x.Send(It.IsAny<RecordOpenedPublicReferralCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
