using Moq;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Offer.Commands;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Queries;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntity = Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// PublicOfferController (AGENTS.md Chunk 11B) — [AllowAnonymous] + [HasPermissionSkipValidate] +
/// [EnableRateLimiting("public-application")], keyed by an opaque Offer.Token, not a jobId. No
/// .WithPermission()/.WithInvalidAuthorizationHeader() anywhere — genuinely no auth header on
/// these requests. See PublicCareerSiteControllerIT's own doc comment for the tenant-slug/
/// TenantId fixture note.
///
/// Fixture strategy: this batch bypasses IOfferService entirely and inserts a Ticket + Offer
/// directly into the seeded InMemory TenantDataContext (same direct-EF-write style the scaffold's
/// own second worked example uses for a Job row) rather than driving the full authenticated
/// Extend workflow through TicketController — the public controller only ever reads/mutates an
/// Offer by its Token + Status, so a hand-built row in the right status is equivalent input.
/// </summary>
public class PublicOfferControllerIT : IntegrationTestBase
{
    private const string ValidSlug = "acme-test";

    public PublicOfferControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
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
        .Add(PublicOfferController.PublicPath)
        .Add(ValidSlug)
        .Add(PublicOfferController.ControllerMainPath)
        .Add(token);

    private (Guid TicketId, string Token) CreateExtendedOffer()
    {
        using var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var stageId = context.PipelineStage.First(x => x.PipelineId == pipelineId).Id;

        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = $"{Guid.NewGuid():N}@example.com" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();

        var ticket = new TenantEntity.Ticket
        {
            Title = "t",
            CandidateId = candidate.Id,
            JobId = job.Id,
            CurrentStageId = stageId,
            PortalToken = Guid.NewGuid().ToString("N"),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();

        var token = Guid.NewGuid().ToString("N");
        var offer = new TenantEntity.Offer
        {
            TicketId = ticket.Id,
            Status = OfferStatusConstants.Extended,
            CompensationAmount = 150000m,
            CompensationCurrency = "USD",
            StartDate = DateTime.UtcNow.AddDays(30),
            Token = token,
            ExtendedAt = DateTime.UtcNow,
        };
        context.Offer.Add(offer);
        context.SaveChanges();

        return (ticket.Id, token);
    }

    [Fact]
    public async Task Get_ForAnExtendedOffer_ReturnsOk()
    {
        var (_, token) = CreateExtendedOffer();

        var response = await CreateGetRequest(DomainPath(token)).SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Get_UnknownToken_ReturnsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetByTokenOfferQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException(nameof(PublicOfferController)));

        var response = await CreateGetRequest(DomainPath("not-a-real-token")).SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    [Fact]
    public async Task Accept_ForAnExtendedOffer_ReturnsOk()
    {
        var (_, token) = CreateExtendedOffer();
        var model = new AcceptOfferModel { SignedByName = "Ada Lovelace" };

        var response = await CreatePostRequest($"{DomainPath(token)}/{PublicOfferController.AcceptPath}", model)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Accept_UnknownToken_ReturnsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<AcceptOfferCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException(nameof(PublicOfferController)));

        var model = new AcceptOfferModel { SignedByName = "Ada Lovelace" };

        var response = await CreatePostRequest($"{DomainPath("not-a-real-token")}/{PublicOfferController.AcceptPath}", model)
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    [Fact]
    public async Task Decline_ForAnExtendedOffer_ReturnsOk()
    {
        var (_, token) = CreateExtendedOffer();
        var model = new DeclineOfferModel();

        var response = await CreatePostRequest($"{DomainPath(token)}/{PublicOfferController.DeclinePath}", model)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Decline_UnknownToken_ReturnsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<DeclineOfferCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException(nameof(PublicOfferController)));

        var model = new DeclineOfferModel();

        var response = await CreatePostRequest($"{DomainPath("not-a-real-token")}/{PublicOfferController.DeclinePath}", model)
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }
}
