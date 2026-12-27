using MediatR;
using Moq;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.Application.Commands;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Queries;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntity = Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// PublicApplicationController (AGENTS.md Chunk 7/8) — [AllowAnonymous] +
/// [HasPermissionSkipValidate] + [EnableRateLimiting("public-application")] at the class level.
/// No .WithPermission()/.WithInvalidAuthorizationHeader() anywhere — these requests carry no
/// auth-related header at all (the real anonymous shape). See PublicCareerSiteControllerIT's own
/// doc comment for why the seeded Admin Tenant row's Id need not equal _factory.TenantId.
/// </summary>
public class PublicApplicationControllerIT : IntegrationTestBase
{
    private const string ValidSlug = "acme-test";

    public PublicApplicationControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
        using var context = AdminDataContextType.Create(_factory.AdminOptions);
        if (!context.Tenant.Any(x => x.Slug == ValidSlug))
        {
            context.Tenant.Add(new AdminEntity.Tenant { Name = "Acme Test Co", Slug = ValidSlug, IsCreated = true });
            context.SaveChanges();
        }
    }

    private static TestUrl DomainPath(Guid jobId) => BaseUrl()
        .Add(PublicApplicationController.PublicPath)
        .Add(ValidSlug)
        .Add(PublicApplicationController.ControllerMainPath)
        .Add(jobId.ToString());

    private TenantEntity.Job CreatePostedJob()
    {
        using var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var job = new TenantEntity.Job
        {
            Title = "Staff Engineer",
            PipelineId = pipelineId,
            IsPosted = true,
            IsOpen = true,
            IsConfidential = false,
            PostedAt = DateTime.UtcNow,
        };
        context.Job.Add(job);
        context.SaveChanges();
        return job;
    }

    [Fact]
    public async Task GetQuestions_ForAPostedJob_ReturnsOk()
    {
        // Arrange
        var job = CreatePostedJob();
        var mockResult = Fake.Of<ListItemsModel<JobQuestionModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<GetQuestionsAnonymousApplicationQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        // Act
        var response = await CreateGetRequest($"{DomainPath(job.Id)}/{PublicApplicationController.QuestionsPath}")
            .SendAsync(_client);

        // Assert
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetQuestions_UnknownJobId_ReturnsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetQuestionsAnonymousApplicationQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException(nameof(PublicApplicationController)));

        var response = await CreateGetRequest($"{DomainPath(Guid.NewGuid())}/{PublicApplicationController.QuestionsPath}")
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    [Fact]
    public async Task Apply_ForAPostedJob_ReturnsOk()
    {
        // Arrange
        var job = CreatePostedJob();
        var model = new SubmitApplicationModel
        {
            FirstName = "Ada",
            LastName = "Lovelace",
            Email = $"{Guid.NewGuid():N}@example.com",
        };
        var mockResult = Fake.Of<TicketModel>();
        _mediator.Setup(x => x.Send(It.IsAny<SubmitAnonymousApplicationCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        // Act
        var response = await CreatePostRequest($"{DomainPath(job.Id)}/{PublicApplicationController.ApplyPath}", model)
            .SendAsync(_client);

        // Assert
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Apply_ForAnExternalJob_Returns409WithTheStableCode()
    {
        // Chunk 46c: a client-owned job is applied for on the source site; the service throws
        // ConflictException("apply_on_source_site"), which the shared handler maps to a coded 409.
        var job = CreatePostedJob();
        _mediator.Setup(x => x.Send(It.IsAny<SubmitAnonymousApplicationCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Nullref.HireHub.Services.Models.ConflictException("apply_on_source_site", "Apply on the source site."));
        var model = new SubmitApplicationModel { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };

        var response = await CreatePostRequest($"{DomainPath(job.Id)}/{PublicApplicationController.ApplyPath}", model)
            .SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.Conflict, response.StatusCode);
        using var document = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("apply_on_source_site", document.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Apply_WithAReferralCode_HandsItToTheCommand_UnchangedAndStillSucceeds()
    {
        // Phase 3: the career site sends the remembered ?ref= code as ReferralCode; whether it is good is the service's call (a bad one is silently ignored there).
        var job = CreatePostedJob();
        SubmitAnonymousApplicationCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<SubmitAnonymousApplicationCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<TicketModel>, CancellationToken>((command, _) => sent = (SubmitAnonymousApplicationCommand)command)
            .ReturnsAsync(Fake.Of<TicketModel>());
        var model = new SubmitApplicationModel { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com", ReferralCode = "ABCDEFGHJKLM" };

        var response = await CreatePostRequest($"{DomainPath(job.Id)}/{PublicApplicationController.ApplyPath}", model)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.NotNull(sent);
        Assert.Equal(job.Id, sent!.JobId);
        Assert.Equal("ABCDEFGHJKLM", sent.Model.ReferralCode);
    }

    [Fact]
    public async Task Apply_UnknownJobId_ReturnsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<SubmitAnonymousApplicationCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException(nameof(PublicApplicationController)));

        var model = new SubmitApplicationModel { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };

        var response = await CreatePostRequest($"{DomainPath(Guid.NewGuid())}/{PublicApplicationController.ApplyPath}", model)
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    [Fact]
    public async Task RecordFunnelEvents_ForAPostedJob_ReturnsNoContent()
    {
        // Arrange
        var job = CreatePostedJob();
        var events = new List<FunnelEventModel>
        {
            new() { SessionId = Guid.NewGuid(), EventType = ApplicationFunnelEventTypeConstants.Started },
        };
        _mediator.Setup(x => x.Send(It.IsAny<RecordFunnelEventsAnonymousApplicationCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Unit.Value);

        // Act
        var response = await CreatePostRequest($"{DomainPath(job.Id)}/{PublicApplicationController.FunnelEventsPath}", events)
            .SendAsync(_client);

        // Assert
        await AssertNoContentResponse(response);
    }

    // TODO: RecordFunnelEvents has no local try/catch(EntityNotFoundException) in the controller
    // (unlike GetQuestions/Apply) — reading AnonymousApplicationService.RecordFunnelEvents was not
    // done as part of this batch, so whether an unknown jobId here 404s, no-ops, or 500s is
    // unverified; not asserting a specific status for that case rather than guessing.

    // TODO: UploadResume is deliberately NOT covered by a [Fact] here. RestApi/appsettings.json
    // was written when resume storage was a local-disk store that needed a "ResumeStoragePath" the factory did
    // not supply. Resumes now go through DocumentStorage and CustomWebApplicationFactory injects "FakeAws": "true"
    // (Nullref S3 fake), so a happy-path test for this action is now possible; still not written.
}
