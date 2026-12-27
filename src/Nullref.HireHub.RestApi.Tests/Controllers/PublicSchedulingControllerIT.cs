using Moq;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Interview.Commands;
using Nullref.HireHub.Services.Core.Features.Interview.Models;
using Nullref.HireHub.Services.Core.Features.Interview.Queries;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntity = Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// PublicSchedulingController (AGENTS.md Chunk 10) — [AllowAnonymous] +
/// [HasPermissionSkipValidate] + [EnableRateLimiting("public-application")], keyed by an opaque
/// InterviewSlotOffer.Token. No .WithPermission()/.WithInvalidAuthorizationHeader() anywhere.
/// Same direct-EF fixture strategy PublicOfferControllerIT uses — a hand-built
/// InterviewSlotOffer + InterviewSlotOption row in the right (Open, unexpired) state, bypassing
/// IInterviewSlotOfferService.Create's own staff-authorization path entirely, since this
/// controller only ever reads/mutates by Token + Status.
/// </summary>
public class PublicSchedulingControllerIT : IntegrationTestBase
{
    private const string ValidSlug = "acme-test";

    public PublicSchedulingControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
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
        .Add(PublicSchedulingController.PublicPath)
        .Add(ValidSlug)
        .Add(PublicSchedulingController.ControllerMainPath)
        .Add(token);

    private (Guid OptionId, string Token) CreateOpenSlotOffer()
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
        var offer = new TenantEntity.InterviewSlotOffer
        {
            TicketId = ticket.Id,
            Token = token,
            Status = InterviewSlotOfferStatusConstants.Open,
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            CreatedByUserId = Guid.NewGuid(),
            ParticipantUserIds = [Guid.NewGuid()],
        };
        context.InterviewSlotOffer.Add(offer);
        context.SaveChanges();

        var option = new TenantEntity.InterviewSlotOption
        {
            InterviewSlotOfferId = offer.Id,
            Start = DateTime.UtcNow.AddDays(1),
            End = DateTime.UtcNow.AddDays(1).AddMinutes(30),
        };
        context.InterviewSlotOption.Add(option);
        context.SaveChanges();

        return (option.Id, token);
    }

    [Fact]
    public async Task Get_ForAnOpenUnexpiredToken_ReturnsOk()
    {
        var (_, token) = CreateOpenSlotOffer();

        var response = await CreateGetRequest(DomainPath(token)).SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Get_UnknownToken_ReturnsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetByTokenInterviewSlotOfferQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException(nameof(PublicSchedulingController)));

        var response = await CreateGetRequest(DomainPath("not-a-real-token")).SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    [Fact]
    public async Task Select_ForAnOpenUnexpiredToken_ReturnsOk()
    {
        var (optionId, token) = CreateOpenSlotOffer();
        var model = new SelectInterviewSlotModel { InterviewSlotOptionId = optionId };

        var response = await CreatePostRequest($"{DomainPath(token)}/{PublicSchedulingController.SelectPath}", model)
            .SendAsync(_client);

        // TODO: unverified beyond source reading — InterviewSlotOfferService.SelectSlot delegates
        // to InterviewSchedulingService.CreateFromSelfScheduling (InterviewSlotOfferServiceTests'
        // own "SucceedsForATicketOnAConfidentialJob" regression test comment, confirmed reading
        // that method exists), which itself calls ICalendarSyncService.Sync — this test host
        // registers whatever ICalendarSyncService Program.cs's real DI wires up (NoopCalendarSyncService
        // per AGENTS.md Chunk 10, "needs no configuration"), so this should be safe, but it has not
        // been run against a compiler to rule out an unexpected dependency failing to resolve here.
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Select_UnknownToken_ReturnsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<SelectSlotInterviewSlotOfferCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException(nameof(PublicSchedulingController)));

        var model = new SelectInterviewSlotModel { InterviewSlotOptionId = Guid.NewGuid() };

        var response = await CreatePostRequest($"{DomainPath("not-a-real-token")}/{PublicSchedulingController.SelectPath}", model)
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }
}
