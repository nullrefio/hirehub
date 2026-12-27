using MediatR;
using Microsoft.EntityFrameworkCore;
using Moq;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Models;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Queries;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Queries;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Models;
using Nullref.HireHub.Services.Core.Features.Email.Commands;
using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Queries;
using Nullref.HireHub.Services.Core.Features.Geography.Models;
using Nullref.HireHub.Services.Core.Features.Geography.Queries;
using Nullref.HireHub.Services.Core.Features.Interview.Commands;
using Nullref.HireHub.Services.Core.Features.Interview.Models;
using Nullref.HireHub.Services.Core.Features.Interview.Queries;
using Nullref.HireHub.Services.Core.Features.Offer.Commands;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Queries;
using Nullref.HireHub.Services.Core.Features.Scorecard.Models;
using Nullref.HireHub.Services.Core.Features.Scorecard.Queries;
using Nullref.HireHub.Services.Core.Features.Ticket.Commands;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Queries;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// Integration tests for TicketController — the most complex controller in this project (~29
/// actions: board/list/ghosted, CRUD, stage moves, history, emails, interview panels, interview
/// slot offers, offers, bulk stage move). See _chunk-notes/rest-api-tests-scaffold.md for the
/// full IT-project spec this class follows (DB-swap, auth-faking, DomainPath convention) and
/// _chunk-notes/rest-api-tests-batch-3-ticket.md for this class's own coverage notes.
///
/// Every sub-resource action needs a real Ticket (and that needs a real Job) to exist first —
/// see the CreateJobAsync/CreateTicketAsync/CreateJobAndTicketAsync helpers below, which insert
/// directly via a fresh TenantDataContext against the same InMemory database
/// CustomWebApplicationFactory seeded/swapped in (same pattern the scaffold's own second worked
/// example demonstrates), rather than going through TicketController.Create/JobController.Create
/// for arrange-phase setup. Where an action's happy path needs a specific state a full workflow
/// would take several steps to reach (e.g. an Approved offer with a template, ready to Extend),
/// the corresponding entity is seeded directly at that state rather than driving every
/// intermediate transition through HTTP — OfferService/InterviewSchedulingService/
/// InterviewSlotOfferService only check the entity's current persisted state, not how it got
/// there, so this is a faithful test of the controller/permission wiring even though it isn't a
/// full state-machine walk.
///
/// A 401/unauthenticated [Fact] never needs real arranged data — TestAuthHandler's NoResult()
/// short-circuits before model binding or any DB access, so a random Guid route/body id is fine
/// for every *_Unauthenticated case below.
/// </summary>
public class TicketControllerIT : IntegrationTestBase
{
    public TicketControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(TicketController.ControllerMainPath);

    // ---- Arrange helpers ----

    private TenantDataContextType OpenContext() => TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);

    private async Task<Guid> GetDefaultPipelineIdAsync()
    {
        using var context = OpenContext();
        var pipeline = await context.Pipeline.AsNoTracking().FirstAsync(x => x.IsDefault);
        return pipeline.Id;
    }

    /// <summary>Stage name must be one of TenantSeedDataService's six default stages ("New",
    /// "Screening", "Interview", "Offer", "Hired", "Rejected").</summary>
    private async Task<Guid> GetStageIdAsync(string stageName)
    {
        using var context = OpenContext();
        var stage = await context.PipelineStage.AsNoTracking().FirstAsync(x => x.Name == stageName);
        return stage.Id;
    }

    private async Task<Guid> CreateJobAsync(bool isConfidential = false)
    {
        var pipelineId = await GetDefaultPipelineIdAsync();

        using var context = OpenContext();
        var job = new TenantEntity.Job
        {
            Title = $"Test Job {Guid.NewGuid():N}",
            IsOpen = true,
            IsConfidential = isConfidential,
            PipelineId = pipelineId,
        };
        context.Job.Add(job);
        await context.SaveChangesAsync();
        return job.Id;
    }

    private async Task<Guid> CreateCandidateAsync(string? email = null)
    {
        using var context = OpenContext();
        var candidate = new TenantEntity.Candidate
        {
            FirstName = "Test",
            LastName = "Candidate",
            Email = email ?? $"{Guid.NewGuid():N}@test.local",
        };
        context.Candidate.Add(candidate);
        await context.SaveChangesAsync();
        return candidate.Id;
    }

    /// <summary>Inserts a Ticket directly at the "New" (first, Active-kind) stage — the same
    /// stage TicketService.Create would place it at.</summary>
    private async Task<Guid> CreateTicketAsync(Guid jobId, Guid? candidateId = null)
    {
        var stageId = await GetStageIdAsync("New");
        var resolvedCandidateId = candidateId ?? await CreateCandidateAsync();

        using var context = OpenContext();
        var ticket = new TenantEntity.Ticket
        {
            Title = "Test Ticket",
            CandidateId = resolvedCandidateId,
            JobId = jobId,
            CurrentStageId = stageId,
            CurrentStageEnteredAt = DateTime.UtcNow,
            PortalToken = Guid.NewGuid().ToString("N"),
        };
        context.Ticket.Add(ticket);
        await context.SaveChangesAsync();
        return ticket.Id;
    }

    private async Task<(Guid JobId, Guid TicketId)> CreateJobAndTicketAsync()
    {
        var jobId = await CreateJobAsync();
        var ticketId = await CreateTicketAsync(jobId);
        return (jobId, ticketId);
    }

    /// <summary>Grants a fake participant UserId Interviewer on a job — satisfies
    /// InterviewParticipantValidator, which CreateInterviewPanel/CreateInterviewSlotOffer both
    /// call (TIER0-CHUNK10-SPEC.md §0 Decision 3). The UserId itself never needs a real
    /// UserAccount row — the validator only checks JobRoleActor.</summary>
    private async Task<Guid> GrantInterviewerAsync(Guid jobId)
    {
        var userId = Guid.NewGuid();
        using var context = OpenContext();
        context.JobRoleActor.Add(new TenantEntity.JobRoleActor
        {
            JobId = jobId,
            JobRole = JobRoleConstants.Interviewer,
            UserId = userId,
        });
        await context.SaveChangesAsync();
        return userId;
    }

    private async Task<Guid> CreateInterviewPanelAsync(Guid ticketId)
    {
        using var context = OpenContext();
        var panel = new TenantEntity.InterviewPanel
        {
            TicketId = ticketId,
            Status = InterviewPanelStatusConstants.Scheduled,
            ScheduledStart = DateTime.UtcNow.AddDays(1),
            ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1),
        };
        context.InterviewPanel.Add(panel);
        await context.SaveChangesAsync();
        return panel.Id;
    }

    private async Task<Guid> CreateInterviewSlotOfferAsync(Guid ticketId)
    {
        using var context = OpenContext();
        var offer = new TenantEntity.InterviewSlotOffer
        {
            TicketId = ticketId,
            Token = Guid.NewGuid().ToString("N"),
            Status = InterviewSlotOfferStatusConstants.Open,
            ExpiresAt = DateTime.UtcNow.AddDays(3),
            CreatedByUserId = Guid.NewGuid(),
            ParticipantUserIds = [Guid.NewGuid()],
        };
        context.InterviewSlotOffer.Add(offer);
        await context.SaveChangesAsync();
        return offer.Id;
    }

    /// <summary>Seeds an Offer directly at <paramref name="status"/> — see this class's own
    /// doc comment for why direct-at-state seeding is used instead of driving every intermediate
    /// state transition through HTTP.</summary>
    private async Task<Guid> CreateOfferAsync(Guid ticketId, OfferStatusConstants status, Guid? offerLetterTemplateId = null)
    {
        using var context = OpenContext();
        var offer = new TenantEntity.Offer
        {
            TicketId = ticketId,
            Status = status,
            CompensationAmount = 100_000m,
            CompensationCurrency = "USD",
            StartDate = DateTime.UtcNow.AddDays(14),
            OfferLetterTemplateId = offerLetterTemplateId,
        };
        context.Offer.Add(offer);
        await context.SaveChangesAsync();
        return offer.Id;
    }

    private async Task<Guid> CreateOfferLetterTemplateAsync()
    {
        using var context = OpenContext();
        var template = new TenantEntity.OfferLetterTemplate
        {
            Name = $"Template {Guid.NewGuid():N}",
            Subject = "Your offer",
            Body = "Congratulations, welcome aboard.",
        };
        context.OfferLetterTemplate.Add(template);
        await context.SaveChangesAsync();
        return template.Id;
    }

    /// <summary>OfferService.Extend throws EntityNotFoundException if no Company row exists at
    /// all — TenantSeedDataService does not seed one, so any Extend test must call this
    /// first.</summary>
    private async Task EnsureCompanyAsync()
    {
        using var context = OpenContext();
        if (!await context.Company.AsNoTracking().AnyAsync())
        {
            context.Company.Add(new TenantEntity.Company { Name = "Test Co" });
            await context.SaveChangesAsync();
        }
    }

    // ---- GetBoard ----

    [Fact]
    public async Task GetBoard_WithViewKanbanBoardPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<ListItemsModel<TicketModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<ListBoardTicketQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(TicketController.BoardPath))
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    // ---- savedViewId (Chunk 52e) ----

    [Fact]
    public async Task GetBoard_PassesTheSavedViewIdOn_AndOmittedMeansNone()
    {
        var sent = new List<ListBoardTicketQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListBoardTicketQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<ListItemsModel<TicketModel>>, CancellationToken>((query, _) => sent.Add((ListBoardTicketQuery)query))
            .ReturnsAsync(Fake.Of<ListItemsModel<TicketModel>>());
        var path = DomainPath.Add(TicketController.BoardPath);
        var viewId = Guid.NewGuid();

        await AssertOkResponse(await CreateGetRequest(path).WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));
        await AssertOkResponse(await CreateGetRequest($"{path}?savedViewId={viewId}").WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));

        Assert.Equal(2, sent.Count);
        Assert.Null(sent[0].SavedViewId);
        Assert.Equal(viewId, sent[1].SavedViewId);
    }

    [Fact]
    public async Task GetBoardSignals_PassesTheSavedViewIdOn()
    {
        var sent = new List<ListSignalsBoardSignalsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListSignalsBoardSignalsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<ListItemsModel<BoardCardSignalsModel>>, CancellationToken>((query, _) => sent.Add((ListSignalsBoardSignalsQuery)query))
            .ReturnsAsync(Fake.Of<ListItemsModel<BoardCardSignalsModel>>());
        var viewId = Guid.NewGuid();

        await AssertOkResponse(await CreateGetRequest($"{DomainPath.Add(TicketController.BoardSignalsPath)}?savedViewId={viewId}")
            .WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));

        Assert.Equal(viewId, Assert.Single(sent).SavedViewId);
    }

    [Fact]
    public async Task GetBoard_AndSignals_WithAViewTheCallerCannotUse_AreNotFound()
    {
        // The service throws KeyNotFoundException for someone else's private view (and an unknown one): the API answers 404, never 403.
        _mediator.Setup(x => x.Send(It.IsAny<ListBoardTicketQuery>(), It.IsAny<CancellationToken>())).ThrowsAsync(new KeyNotFoundException("SavedView not found or not visible."));
        _mediator.Setup(x => x.Send(It.IsAny<ListSignalsBoardSignalsQuery>(), It.IsAny<CancellationToken>())).ThrowsAsync(new KeyNotFoundException("SavedView not found or not visible."));
        var viewId = Guid.NewGuid();

        await AssertNotFoundResponse(await CreateGetRequest($"{DomainPath.Add(TicketController.BoardPath)}?savedViewId={viewId}")
            .WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));
        await AssertNotFoundResponse(await CreateGetRequest($"{DomainPath.Add(TicketController.BoardSignalsPath)}?savedViewId={viewId}")
            .WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));
    }

    [Fact]
    public async Task GetBoard_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(TicketController.BoardPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- GetBoardSignals (Chunk 52a) ----

    [Fact]
    public async Task GetBoardSignals_WithViewKanbanBoardPermission_ReturnsOk_AndSendsTheSignalsQuery()
    {
        var mockResult = Fake.Of<ListItemsModel<BoardCardSignalsModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<ListSignalsBoardSignalsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(TicketController.BoardSignalsPath))
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<ListSignalsBoardSignalsQuery>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetBoardSignals_ResponseShape_IsCamelCaseWithStringEnumsAndNoOfferAmount()
    {
        var ticketId = Guid.NewGuid();
        var mockResult = new ListItemsModel<BoardCardSignalsModel>
        {
            Items =
            [
                new BoardCardSignalsModel
                {
                    TicketId = ticketId,
                    DaysInStage = 6,
                    TargetDays = 4,
                    StageTimeState = BoardStageTimeStateConstants.AtTarget,
                    PendingCandidateAction = CandidatePendingActionKindConstants.RespondToOffer,
                    OfferStatus = OfferStatusConstants.Extended,
                    OfferStartDate = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
                    FeedbackExpected = 2,
                    FeedbackSubmitted = 1,
                    ScorecardYesCount = 1,
                    ScorecardNoCount = 0,
                    Tags = ["icu", "nights"],
                    TagOverflowCount = 1,
                },
            ],
        };
        _mediator.Setup(x => x.Send(It.IsAny<ListSignalsBoardSignalsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(TicketController.BoardSignalsPath))
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var json = await response.Content.ReadAsStringAsync();
        var row = System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("items")[0];

        Assert.Equal(ticketId, row.GetProperty("ticketId").GetGuid());
        Assert.Equal(6, row.GetProperty("daysInStage").GetInt32());
        Assert.Equal(4, row.GetProperty("targetDays").GetInt32());
        Assert.Equal("AtTarget", row.GetProperty("stageTimeState").GetString());
        Assert.Equal("RespondToOffer", row.GetProperty("pendingCandidateAction").GetString());
        Assert.Equal("Extended", row.GetProperty("offerStatus").GetString());
        Assert.Equal(1, row.GetProperty("scorecardYesCount").GetInt32());
        Assert.Equal(new[] { "icu", "nights" }, row.GetProperty("tags").EnumerateArray().Select(x => x.GetString()).ToArray());
        Assert.Equal(1, row.GetProperty("tagOverflowCount").GetInt32());
        Assert.DoesNotContain("amount", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("compensation", json, StringComparison.OrdinalIgnoreCase);

        var typed = System.Text.Json.JsonSerializer.Deserialize<ListItemsModel<BoardCardSignalsModel>>(json, new System.Text.Json.JsonSerializerOptions(EnumAwareJsonOptions) { PropertyNameCaseInsensitive = true })!;
        Assert.Equal(BoardStageTimeStateConstants.AtTarget, typed.Items[0].StageTimeState);
    }

    [Fact]
    public async Task GetBoardSignals_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath.Add(TicketController.BoardSignalsPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<ListSignalsBoardSignalsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetBoardSignals_WithNoPermissionAtAll_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath.Add(TicketController.BoardSignalsPath))
            .WithPermission()
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task GetBoardSignals_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(TicketController.BoardSignalsPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public void GetBoardSignals_IsProtectedByTheSameAttributeAsGetBoard()
    {
        var board = typeof(TicketController).GetMethod(nameof(TicketController.GetBoard))!;
        var signals = typeof(TicketController).GetMethod(nameof(TicketController.GetBoardSignals))!;

        var boardAttribute = (Nullref.HireHub.Hosting.Attributes.HasJobListPermissionAttribute)Attribute.GetCustomAttribute(board, typeof(Nullref.HireHub.Hosting.Attributes.HasJobListPermissionAttribute))!;
        var signalsAttribute = (Nullref.HireHub.Hosting.Attributes.HasJobListPermissionAttribute?)Attribute.GetCustomAttribute(signals, typeof(Nullref.HireHub.Hosting.Attributes.HasJobListPermissionAttribute));

        Assert.NotNull(signalsAttribute);
        Assert.Equal(boardAttribute.Arguments, signalsAttribute!.Arguments);
        Assert.Equal("api/v{version:apiVersion}/tickets", typeof(TicketController).GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.RouteAttribute), false).Cast<Microsoft.AspNetCore.Mvc.RouteAttribute>().Single().Template);
        Assert.Equal("board/signals", ((Microsoft.AspNetCore.Mvc.HttpGetAttribute)Attribute.GetCustomAttribute(signals, typeof(Microsoft.AspNetCore.Mvc.HttpGetAttribute))!).Template);
    }

    // ---- Ghosted ----

    [Fact]
    public async Task Ghosted_WithViewCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<ListItemsModel<GhostedTicketModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<GetGhostedTicketsTicketQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(TicketController.GhostedPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Ghosted_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(TicketController.GhostedPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- List ----

    [Fact]
    public async Task List_WithViewKanbanBoardPermission_ReturnsOk()
    {
        var mockResult = Fake.PagedOf<TicketModel>(10, 5);
        _mediator.Setup(x => x.Send(It.IsAny<ListTicketQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task List_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- Get ----

    [Fact]
    public async Task Get_WithViewKanbanBoardPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<TicketModel>();
        _mediator.Setup(x => x.Send(It.IsAny<GetTicketQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Get_ReturnsWhereTheApplicationCameFromAndWhatTheIntegrationClientsFormCollected()
    {
        // Chunk 46e: the ticket the Angular "Submitted via {client}" section reads.
        var clientId = Guid.NewGuid();
        _mediator.Setup(x => x.Send(It.IsAny<GetTicketQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TicketModel
            {
                Title = "Dana Reyes",
                Source = "Board A / Indeed",
                IntegrationClientId = clientId,
                IntegrationClientName = "Board A",
                ExternalSubmission = new TicketExternalSubmissionModel
                {
                    CoverLetter = "Hello",
                    SubmittedAt = new DateTime(2026, 9, 29, 13, 58, 0, DateTimeKind.Utc),
                    SupplementalAnswers = [new TicketExternalAnswerModel { Question = "Compact licence?", Answer = "Yes" }],
                },
            });

        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
        using var body = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.Equal("Board A / Indeed", root.GetProperty("source").GetString());
        Assert.Equal(clientId, root.GetProperty("integrationClientId").GetGuid());
        Assert.Equal("Board A", root.GetProperty("integrationClientName").GetString());
        var submission = root.GetProperty("externalSubmission");
        Assert.Equal("Hello", submission.GetProperty("coverLetter").GetString());
        Assert.Equal("Compact licence?", submission.GetProperty("supplementalAnswers")[0].GetProperty("question").GetString());
    }

    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- Create ----

    [Fact]
    public async Task Create_WithEditCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<TicketModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateTicketCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(DomainPath, new CreateTicketModel
        {
            Title = "New Ticket",
            CandidateId = Guid.NewGuid(),
            JobId = Guid.NewGuid(),
        })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Create_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(DomainPath, new CreateTicketModel
        {
            Title = "New Ticket",
            CandidateId = Guid.NewGuid(),
            JobId = Guid.NewGuid(),
        })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- Update ----

    [Fact]
    public async Task Update_WithEditCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<TicketModel>();
        _mediator.Setup(x => x.Send(It.IsAny<UpdateTicketCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePutRequest(DomainPath.Add(Guid.NewGuid()), new UpdateTicketModel
        {
            Title = "Updated Ticket",
        })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Update_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePutRequest(DomainPath.Add(Guid.NewGuid()), new UpdateTicketModel
        {
            Title = "Updated Ticket",
        })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- Delete ----

    [Fact]
    public async Task Delete_WithEditCandidatesPermission_ReturnsNoContent()
    {
        _mediator.Setup(x => x.Send(It.IsAny<DeleteTicketCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Unit.Value);

        var response = await CreateDeleteRequest(DomainPath.Add(Guid.NewGuid()))
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertNoContentResponse(response);
    }

    [Fact]
    public async Task Delete_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateDeleteRequest(DomainPath.Add(Guid.NewGuid()))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- Block / Unblock (Chunk 52c) ----

    [Fact]
    public async Task Block_WithEditCandidatesPermission_ReturnsOk_AndSendsTheCommandWithTheReason()
    {
        var ticketId = Guid.NewGuid();
        BlockTicketCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<BlockTicketCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<TicketModel>, CancellationToken>((command, _) => sent = (BlockTicketCommand)command)
            .ReturnsAsync(Fake.Of<TicketModel>());

        var response = await CreatePostRequest(DomainPath.Add(ticketId).Add(TicketController.BlockPath), new BlockTicketModel { Reason = "Waiting on the licence check" })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.NotNull(sent);
        Assert.Equal(ticketId, sent!.Id);
        Assert.Equal("Waiting on the licence check", sent.Model.Reason);
    }

    [Fact]
    public async Task Block_WithWrongPermission_ReturnsForbidden_AndSendsNothing()
    {
        var response = await CreatePostRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.BlockPath), new BlockTicketModel { Reason = "Waiting on the licence check" })
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<BlockTicketCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Block_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.BlockPath), new BlockTicketModel { Reason = "Waiting on the licence check" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    public async Task Block_WithAReasonThatIsTooShort_ReturnsBadRequest_AndSendsNothing(string reason)
    {
        var response = await CreatePostRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.BlockPath), new BlockTicketModel { Reason = reason })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
        _mediator.Verify(x => x.Send(It.IsAny<BlockTicketCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Block_WithAReasonOver280Characters_ReturnsBadRequest()
    {
        var response = await CreatePostRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.BlockPath), new BlockTicketModel { Reason = new string('x', 281) })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Unblock_WithEditCandidatesPermission_ReturnsOk_AndSendsTheCommand()
    {
        var ticketId = Guid.NewGuid();
        _mediator.Setup(x => x.Send(It.Is<UnblockTicketCommand>(c => c.Id == ticketId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Fake.Of<TicketModel>());

        var response = await CreateDeleteRequest(DomainPath.Add(ticketId).Add(TicketController.BlockPath))
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<UnblockTicketCommand>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Unblock_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateDeleteRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.BlockPath))
            .WithPermission(PermissionConstants.MoveTicketStage)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Unblock_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateDeleteRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.BlockPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- MoveStage ----

    [Fact]
    public async Task MoveStage_WithMoveTicketStagePermission_ReturnsOk()
    {
        var mockResult = Fake.Of<TicketModel>();
        _mediator.Setup(x => x.Send(It.IsAny<MoveStageTicketCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateRequest(
                HttpMethod.Patch,
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.StagePath),
                new MoveTicketStageModel { StageId = Guid.NewGuid() })
            .WithPermission(PermissionConstants.MoveTicketStage)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }
    // MoveStage is [HttpPatch] — IntegrationTestBaseScaffold has no dedicated
    // CreatePatchRequest, but it does expose CreateRequest(HttpMethod, TestUrl/string, TBody)
    // (confirmed via the pinned Nullref.Common.Testing package's own metadata, not guessed), so
    // that's used directly here with HttpMethod.Patch rather than a same-verb workaround.

    [Fact]
    public async Task MoveStage_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateRequest(
                HttpMethod.Patch,
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.StagePath),
                new MoveTicketStageModel { StageId = Guid.NewGuid() })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- GetHistory ----

    [Fact]
    public async Task GetHistory_WithViewCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<ListItemsModel<TicketStageTransitionModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<GetHistoryTicketQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.HistoryPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetHistory_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.HistoryPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- GetCredentialReadiness (Chunk 53a) ----

    [Fact]
    public async Task GetCredentialReadiness_WithViewCandidatesPermission_ReturnsOk_AndAsksForThatTicket()
    {
        var sent = new List<GetChecklistCredentialReadinessQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetChecklistCredentialReadinessQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<TicketCredentialChecklistModel>, CancellationToken>((query, _) => sent.Add((GetChecklistCredentialReadinessQuery)query))
            .ReturnsAsync(new TicketCredentialChecklistModel());
        var ticketId = Guid.NewGuid();

        var response = await CreateGetRequest(DomainPath.Add(ticketId).Add(TicketController.CredentialReadinessPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(ticketId, Assert.Single(sent).TicketId);
    }

    [Fact]
    public async Task GetCredentialReadiness_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.CredentialReadinessPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetCredentialReadiness_ForATicketTheCallerCannotSee_IsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetChecklistCredentialReadinessQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KeyNotFoundException("ticket not found"));

        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.CredentialReadinessPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    // ---- GetDistance (Chunk 68a) ----

    [Fact]
    public async Task GetDistance_WithViewCandidatesPermission_ReturnsOk_AndAsksForThatTicket()
    {
        var sent = new List<GetTicketDistanceGeographyQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetTicketDistanceGeographyQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<TicketDistanceModel>, CancellationToken>((query, _) => sent.Add((GetTicketDistanceGeographyQuery)query))
            .ReturnsAsync(new TicketDistanceModel { Status = TicketDistanceStatusConstants.Known, Miles = 12 });
        var ticketId = Guid.NewGuid();

        var response = await CreateGetRequest(DomainPath.Add(ticketId).Add(TicketController.DistancePath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(ticketId, Assert.Single(sent).TicketId);
    }

    [Fact]
    public async Task GetDistance_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.DistancePath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Theory]
    [InlineData(PermissionConstants.ViewKanbanBoard)]
    [InlineData(PermissionConstants.ManageOutcomeReasons)]
    public async Task GetDistance_WithoutViewCandidates_ReturnsForbidden(PermissionConstants permission)
    {
        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.DistancePath))
            .WithPermission(permission)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    // ---- GetEmails ----

    [Fact]
    public async Task GetEmails_WithViewCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<ListItemsModel<TicketEmailModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<ListTicketEmailQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.EmailsPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetEmails_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.EmailsPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- SendEmail ----

    [Fact]
    public async Task SendEmail_WithEditCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<TicketEmailModel>();
        _mediator.Setup(x => x.Send(It.IsAny<SendTicketEmailCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.EmailsPath),
                new SendTicketEmailModel { Subject = "Update on your application", Body = "Hello there." })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task SendEmail_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.EmailsPath),
                new SendTicketEmailModel { Subject = "Subject", Body = "Body" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- GetInterviewPanels ----

    [Fact]
    public async Task GetInterviewPanels_WithViewCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<ListItemsModel<InterviewPanelModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<ListInterviewSchedulingQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewPanelsPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetInterviewPanels_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewPanelsPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- CreateInterviewPanel ----

    [Fact]
    public async Task CreateInterviewPanel_WithEditCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<InterviewPanelModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateInterviewSchedulingCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewPanelsPath),
                new SaveInterviewPanelModel
                {
                    ScheduledStart = DateTime.UtcNow.AddDays(1),
                    ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1),
                    ParticipantUserIds = [Guid.NewGuid()],
                })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task CreateInterviewPanel_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewPanelsPath),
                new SaveInterviewPanelModel
                {
                    ScheduledStart = DateTime.UtcNow.AddDays(1),
                    ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1),
                    ParticipantUserIds = [Guid.NewGuid()],
                })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- UpdateInterviewPanel ----

    [Fact]
    public async Task UpdateInterviewPanel_WithEditCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<InterviewPanelModel>();
        _mediator.Setup(x => x.Send(It.IsAny<UpdateInterviewSchedulingCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePutRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewPanelsPath).Add(Guid.NewGuid()),
                new SaveInterviewPanelModel
                {
                    ScheduledStart = DateTime.UtcNow.AddDays(2),
                    ScheduledEnd = DateTime.UtcNow.AddDays(2).AddHours(1),
                    ParticipantUserIds = [Guid.NewGuid()],
                })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task UpdateInterviewPanel_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePutRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewPanelsPath).Add(Guid.NewGuid()),
                new SaveInterviewPanelModel
                {
                    ScheduledStart = DateTime.UtcNow.AddDays(2),
                    ScheduledEnd = DateTime.UtcNow.AddDays(2).AddHours(1),
                    ParticipantUserIds = [Guid.NewGuid()],
                })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- CancelInterviewPanel ----

    [Fact]
    public async Task CancelInterviewPanel_WithEditCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<InterviewPanelModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CancelInterviewSchedulingCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewPanelsPath).Add(Guid.NewGuid()).Add(TicketController.CancelPath),
                new { })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task CancelInterviewPanel_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewPanelsPath).Add(Guid.NewGuid()).Add(TicketController.CancelPath),
                new { })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- GetInterviewSlotOffers ----

    [Fact]
    public async Task GetInterviewSlotOffers_WithViewCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<ListItemsModel<InterviewSlotOfferModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<ListInterviewSlotOfferQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewSlotOffersPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetInterviewSlotOffers_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewSlotOffersPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- CreateInterviewSlotOffer ----

    [Fact]
    public async Task CreateInterviewSlotOffer_WithEditCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<InterviewSlotOfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateInterviewSlotOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewSlotOffersPath),
                new SaveInterviewSlotOfferModel
                {
                    ExpiresAt = DateTime.UtcNow.AddDays(5),
                    ParticipantUserIds = [Guid.NewGuid()],
                    Options =
                    [
                        new InterviewSlotOptionInputModel
                        {
                            Start = DateTime.UtcNow.AddDays(2),
                            End = DateTime.UtcNow.AddDays(2).AddHours(1),
                        },
                    ],
                })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task CreateInterviewSlotOffer_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewSlotOffersPath),
                new SaveInterviewSlotOfferModel
                {
                    ExpiresAt = DateTime.UtcNow.AddDays(5),
                    ParticipantUserIds = [Guid.NewGuid()],
                    Options =
                    [
                        new InterviewSlotOptionInputModel
                        {
                            Start = DateTime.UtcNow.AddDays(2),
                            End = DateTime.UtcNow.AddDays(2).AddHours(1),
                        },
                    ],
                })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- CancelInterviewSlotOffer ----

    [Fact]
    public async Task CancelInterviewSlotOffer_WithEditCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<InterviewSlotOfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CancelInterviewSlotOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewSlotOffersPath).Add(Guid.NewGuid()).Add(TicketController.CancelPath),
                new { })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task CancelInterviewSlotOffer_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.InterviewSlotOffersPath).Add(Guid.NewGuid()).Add(TicketController.CancelPath),
                new { })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- GetScorecardAttributeCoverage ----

    [Fact]
    public async Task GetScorecardAttributeCoverage_WithViewCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<ListItemsModel<ScorecardAttributeCoverageModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<GetAttributeCoverageInterviewKitQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.ScorecardAttributeCoveragePath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetScorecardAttributeCoverage_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.ScorecardAttributeCoveragePath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- GetOffers ----

    [Fact]
    public async Task GetOffers_WithViewCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<ListItemsModel<OfferModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<ListOfferQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetOffers_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- GetOffer ----

    [Fact]
    public async Task GetOffer_WithViewCandidatesPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<GetOfferQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetOffer_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- CreateOffer ----

    [Fact]
    public async Task CreateOffer_WithExtendOfferPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath),
                new SaveOfferModel
                {
                    CompensationAmount = 120_000m,
                    CompensationCurrency = "USD",
                    StartDate = DateTime.UtcNow.AddDays(14),
                })
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task CreateOffer_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath),
                new SaveOfferModel
                {
                    CompensationAmount = 120_000m,
                    CompensationCurrency = "USD",
                    StartDate = DateTime.UtcNow.AddDays(14),
                })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- UpdateOffer ----

    [Fact]
    public async Task UpdateOffer_WithExtendOfferPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<UpdateOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePutRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()),
                new SaveOfferModel
                {
                    CompensationAmount = 130_000m,
                    CompensationCurrency = "USD",
                    StartDate = DateTime.UtcNow.AddDays(21),
                })
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task UpdateOffer_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePutRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()),
                new SaveOfferModel
                {
                    CompensationAmount = 130_000m,
                    CompensationCurrency = "USD",
                    StartDate = DateTime.UtcNow.AddDays(21),
                })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- SubmitOfferForApproval ----

    [Fact]
    public async Task SubmitOfferForApproval_WithExtendOfferPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<SubmitForApprovalOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()).Add(TicketController.SubmitPath),
                new { })
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task SubmitOfferForApproval_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()).Add(TicketController.SubmitPath),
                new { })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- ApproveOffer ----

    [Fact]
    public async Task ApproveOffer_WithApproveOfferPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<ApproveOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()).Add(TicketController.ApprovePath),
                new { })
            .WithPermission(PermissionConstants.ApproveOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task ApproveOffer_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()).Add(TicketController.ApprovePath),
                new { })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- RejectOffer ----

    [Fact]
    public async Task RejectOffer_WithApproveOfferPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<RejectOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()).Add(TicketController.RejectPath),
                new RejectOfferModel { RejectionReason = "Compensation out of band." })
            .WithPermission(PermissionConstants.ApproveOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task RejectOffer_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()).Add(TicketController.RejectPath),
                new RejectOfferModel { RejectionReason = "Reason" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- ExtendOffer ----

    [Fact]
    public async Task ExtendOffer_WithExtendOfferPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<ExtendOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()).Add(TicketController.ExtendPath),
                new { })
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task ExtendOffer_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()).Add(TicketController.ExtendPath),
                new { })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- RescindOffer ----

    [Fact]
    public async Task RescindOffer_WithExtendOfferPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<OfferModel>();
        _mediator.Setup(x => x.Send(It.IsAny<RescindOfferCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()).Add(TicketController.RescindPath),
                new RescindOfferModel { RescindedReason = "Position eliminated." })
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task RescindOffer_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.Add(Guid.NewGuid()).Add(TicketController.OffersPath).Add(Guid.NewGuid()).Add(TicketController.RescindPath),
                new RescindOfferModel { RescindedReason = "Reason" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- BulkMoveStage ----

    /// <summary>[HasPermissionSkipValidate], not [HasJobPermission]/[HasPermission] — per-ticket
    /// authorization happens inside TicketService.BulkMoveStage (TicketController.cs's own doc
    /// comment, TIER0-CHUNK14-SPEC.md §0 Decision 4). There is deliberately no
    /// BulkMoveStage_WithWrongPermission_ReturnsForbidden case: at the HTTP layer this action is
    /// reachable by ANY authenticated user regardless of permission — a caller with zero
    /// permissions still gets 200, with the batch's own per-item result reporting the ticket as
    /// unauthorized (Succeeded = false), never a 403 at the controller.</summary>
    [Fact]
    public async Task BulkMoveStage_AuthenticatedWithNoPermission_ReturnsOk()
    {
        var mockResult = Fake.Of<ListItemsModel<BulkActionResultModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<BulkMoveStageTicketCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        var response = await CreatePostRequest(
                DomainPath.Add(TicketController.BulkPath).Add(TicketController.MoveStagePath),
                new BulkMoveStageModel { TicketIds = [Guid.NewGuid()], ToStageId = Guid.NewGuid() })
            .WithPermission()
            .SendAsync(_client);

        await AssertOkResponse(response);
    }


    public async Task BulkMoveStage_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.Add(TicketController.BulkPath).Add(TicketController.MoveStagePath),
                new BulkMoveStageModel { TicketIds = [Guid.NewGuid()], ToStageId = Guid.NewGuid() })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // TODO: no dedicated test for the [HasJobPermission]/[HasJobListPermission] job-scoped-grant
    // FALLBACK path itself (a caller with a JobRoleActor grant but no tenant-wide permission
    // successfully reaching Get/MoveStage/GetHistory/GetBoard/List). Every happy-path [Fact]
    // above uses WithPermission(...) — a tenant-wide grant, which JobAuthorizationService's own
    // fast path (HasTenantWidePermission) already satisfies before ever consulting
    // IJobAuthorizationService's job-scoped fallback (confirmed by reading
    // CheckJobPermissionFilter/CheckJobListPermissionFilter/JobAuthorizationService.HasJobPermission
    // in full — the tenant-wide check runs first and short-circuits). Exercising the fallback
    // itself would need a WithPermission()-style extension that authenticates as a user with NO
    // tenant-wide grant but a seeded JobRoleActor row instead — TestUserProvisioner only builds
    // users from a permission set, not from a JobRoleActor grant, so this would need a new helper
    // in TestAuthentication.cs, out of scope for this controller-only pass.

    // ---- GetGrid (Chunk 59a) ----

    [Fact]
    public async Task GetGrid_WithViewKanbanBoardPermission_ReturnsOk_AndPassesTheFiltersOn()
    {
        var sent = new List<ListTicketGridQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListTicketGridQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<PaginatedResponseModel<TicketGridRowModel>>, CancellationToken>((query, _) => sent.Add((ListTicketGridQuery)query))
            .ReturnsAsync(new PaginatedResponseModel<TicketGridRowModel> { Items = [], PageNumber = 1, PageSize = 25, TotalItems = 0 });
        var viewId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var assignee = Guid.NewGuid();

        var response = await CreateGetRequest($"{DomainPath.Add(TicketController.GridPath)}?PageNumber=2&PageSize=25&Order=stage:desc&SavedViewId={viewId}&ClientId={clientId}&AssigneeIds={assignee}&Unassigned=true&BlockedOnly=true&Chip=PastTarget&ColorMode=Rules&Search=ann")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent).Query;
        Assert.Equal(viewId, query.SavedViewId);
        Assert.Equal(clientId, query.ClientId);
        Assert.Equal([assignee], query.AssigneeIds);
        Assert.True(query.Unassigned);
        Assert.True(query.BlockedOnly);
        Assert.Equal(TicketGridChipConstants.PastTarget, query.Chip);
        Assert.Equal(BoardCardColorModeConstants.Rules, query.ColorMode);
        Assert.Equal("stage:desc", query.Order);
        Assert.Equal(2, query.PageNumber);
        Assert.Equal(25, query.PageSize);
        Assert.Equal("ann", query.Search);
    }

    [Fact]
    public async Task GetGrid_WithWrongPermission_ReturnsForbidden_AndSendsNothing()
    {
        var response = await CreateGetRequest($"{DomainPath.Add(TicketController.GridPath)}?PageNumber=1&PageSize=25")
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<ListTicketGridQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetGrid_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath.Add(TicketController.GridPath)}?PageNumber=1&PageSize=25")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetGrid_WithAViewTheCallerCannotUse_IsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<ListTicketGridQuery>(), It.IsAny<CancellationToken>())).ThrowsAsync(new KeyNotFoundException("SavedView not found or not visible."));

        await AssertNotFoundResponse(await CreateGetRequest($"{DomainPath.Add(TicketController.GridPath)}?PageNumber=1&PageSize=25&SavedViewId={Guid.NewGuid()}")
            .WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));
    }

    [Fact]
    public async Task GetGrid_IsNotShadowedByTheTicketIdRoute()
    {
        _mediator.Setup(x => x.Send(It.IsAny<ListTicketGridQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(new PaginatedResponseModel<TicketGridRowModel> { Items = [], PageNumber = 1, PageSize = 25, TotalItems = 0 });

        await AssertOkResponse(await CreateGetRequest($"{DomainPath.Add(TicketController.GridPath)}?PageNumber=1&PageSize=25")
            .WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetTicketQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---- PatchFields (Chunk 59a) ----

    [Fact]
    public async Task PatchFields_WithEditCandidatesPermission_ReturnsOk_AndSendsTheCommandWithTheBody()
    {
        var ticketId = Guid.NewGuid();
        var assignee = Guid.NewGuid();
        var fieldId = Guid.NewGuid();
        PatchFieldsTicketCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<PatchFieldsTicketCommand>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<TicketModel>, CancellationToken>((command, _) => sent = (PatchFieldsTicketCommand)command)
            .ReturnsAsync(Fake.Of<TicketModel>());

        var response = await CreateRequest(HttpMethod.Patch, DomainPath.Add(ticketId).Add(TicketController.FieldsPath),
                new PatchTicketFieldsModel { AssignedToUserId = assignee, BlockedReason = "Waiting", CustomFieldValues = new Dictionary<Guid, string?> { [fieldId] = "Nights" } })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.NotNull(sent);
        Assert.Equal(ticketId, sent!.Id);
        Assert.Equal(assignee, sent.Model.AssignedToUserId);
        Assert.Equal("Waiting", sent.Model.BlockedReason);
        Assert.Equal("Nights", sent.Model.CustomFieldValues![fieldId]);
    }

    [Fact]
    public async Task PatchFields_WithWrongPermission_ReturnsForbidden_AndSendsNothing()
    {
        var response = await CreateRequest(HttpMethod.Patch, DomainPath.Add(Guid.NewGuid()).Add(TicketController.FieldsPath), new PatchTicketFieldsModel { BlockedReason = "Waiting" })
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<PatchFieldsTicketCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PatchFields_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateRequest(HttpMethod.Patch, DomainPath.Add(Guid.NewGuid()).Add(TicketController.FieldsPath), new PatchTicketFieldsModel { BlockedReason = "Waiting" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task PatchFields_ForATicketTheCallerCannotSee_IsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<PatchFieldsTicketCommand>(), It.IsAny<CancellationToken>())).ThrowsAsync(new Nullref.Common.ModelBases.Exceptions.EntityNotFoundException("PatchFields"));

        var response = await CreateRequest(HttpMethod.Patch, DomainPath.Add(Guid.NewGuid()).Add(TicketController.FieldsPath), new PatchTicketFieldsModel { BlockedReason = "Waiting" })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    [Fact]
    public async Task PatchFields_UnknownAssignee_IsUnprocessable_WithTheCode()
    {
        _mediator.Setup(x => x.Send(It.IsAny<PatchFieldsTicketCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Nullref.HireHub.Services.Models.CodedUnprocessableException("assignee_not_found", "That user does not exist or is no longer active."));

        var response = await CreateRequest(HttpMethod.Patch, DomainPath.Add(Guid.NewGuid()).Add(TicketController.FieldsPath), new PatchTicketFieldsModel { AssignedToUserId = Guid.NewGuid() })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("assignee_not_found", await response.Content.ReadAsStringAsync());
    }
}
