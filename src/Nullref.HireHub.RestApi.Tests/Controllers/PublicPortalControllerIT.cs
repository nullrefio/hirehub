using Moq;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Ticket.Queries;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntity = Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// PublicPortalController (AGENTS.md Chunk 13) — [AllowAnonymous] + [HasPermissionSkipValidate] +
/// [EnableRateLimiting("public-application")], one GET keyed by Ticket.PortalToken (generated at
/// Ticket creation per the entity's own doc comment, not a separate token entity like
/// Offer/InterviewSlotOffer). No .WithPermission()/.WithInvalidAuthorizationHeader() anywhere.
/// </summary>
public class PublicPortalControllerIT : IntegrationTestBase
{
    private const string ValidSlug = "acme-test";

    public PublicPortalControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
        using var context = AdminDataContextType.Create(_factory.AdminOptions);
        if (!context.Tenant.Any(x => x.Slug == ValidSlug))
        {
            context.Tenant.Add(new AdminEntity.Tenant { Name = "Acme Test Co", Slug = ValidSlug, IsCreated = true });
            context.SaveChanges();
        }
    }

    private static TestUrl DomainPath(string token) => BaseUrl()
        .Add(PublicPortalController.PublicPath)
        .Add(ValidSlug)
        .Add(PublicPortalController.ControllerMainPath)
        .Add(token);

    private string CreateTicketWithPortalToken()
    {
        using var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var stageId = context.PipelineStage.First(x => x.PipelineId == pipelineId).Id;

        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = $"{Guid.NewGuid():N}@example.com" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();

        var token = Guid.NewGuid().ToString("N");
        var ticket = new TenantEntity.Ticket
        {
            Title = "t",
            CandidateId = candidate.Id,
            JobId = job.Id,
            CurrentStageId = stageId,
            PortalToken = token,
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();

        return token;
    }

    [Fact]
    public async Task Get_ForAKnownPortalToken_ReturnsOk()
    {
        var token = CreateTicketWithPortalToken();

        var response = await CreateGetRequest(DomainPath(token)).SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Get_UnknownToken_ReturnsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetPublicStatusTicketQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException(nameof(PublicPortalController)));

        var response = await CreateGetRequest(DomainPath("not-a-real-token")).SendAsync(_client);

        await AssertNotFoundResponse(response);
    }
}
