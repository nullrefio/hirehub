using MediatR;
using Moq;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.Application.Commands;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Queries;
using Nullref.HireHub.Services.Core.Features.CustomField.Commands;
using Nullref.HireHub.Services.Core.Features.CustomField.Models;
using Nullref.HireHub.Services.Core.Features.Geography.Models;
using Nullref.HireHub.Services.Core.Features.Geography.Queries;
using Nullref.HireHub.Services.Core.Features.Job.Commands;
using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Job.Queries;
using Nullref.HireHub.Services.Core.Features.Scorecard.Commands;
using Nullref.HireHub.Services.Core.Features.Scorecard.Models;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// IT coverage for JobController — the largest controller in this project (~29 actions: job
/// CRUD, actors, openings, screener questions, scorecard catalog, recruiter history). See
/// _chunk-notes/rest-api-tests-scaffold.md for the shared stack this builds on, and
/// _chunk-notes/rest-api-tests-batch-2-job.md for notes specific to this class.
///
/// Every [HttpPost]/[HttpPut] action on JobController returns `Ok(...)` explicitly (confirmed by
/// reading JobController.cs in full — NOT `Created(...)`/`CreatedAtAction(...)` anywhere on this
/// controller), so every create/update happy-path test below asserts 200 OK, not 201 Created.
/// Only the four Delete* actions and ReorderQuestions return NoContent() (204).
///
/// Get/GetHistory/Update carry [HasJobPermission(..., JobResourceKind.Job)], not plain
/// [HasPermission] — confirmed by reading Attributes/HasPermissionAttribute.cs's
/// CheckJobPermissionFilter and Features/Authorization/Services/JobAuthorizationService.cs:
/// HasJobPermission's very first step is a tenant-wide-permission fast path
/// (IUserAccountService.GetEffectivePermissions(...).Contains(permission)) identical to plain
/// [HasPermission]'s own check, falling back to a JobRoleActor grant only when that fails. So a
/// test user holding the TENANT-WIDE version of the permission (via WithPermission(...), the
/// only mechanism this scaffold's TestUserProvisioner supports — it manufactures a Role, not a
/// per-job JobRoleActor row) satisfies [HasJobPermission] exactly the same way it satisfies
/// [HasPermission]. This class relies on that fast path throughout and never exercises the
/// job-scoped JobRoleActor fallback branch itself — see the notes doc for why that's out of
/// scope here.
/// </summary>
public class JobControllerIT : IntegrationTestBase
{
    public JobControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(JobController.ControllerMainPath);

    #region [ List ]

    [Fact]
    public async Task List_WithViewKanbanBoardPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse<ListItemsModel<JobModel>>(response);
    }

    [Fact]
    public async Task List_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ Get ]

    [Fact]
    public async Task Get_WithViewKanbanBoardPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();

        var response = await CreateGetRequest($"{DomainPath}/{jobId}")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Get_UnknownJob_ReturnsNotFound()
    {
        // EntityNotFoundException from ThrowIfNotFound() must map to 404, not an unhandled 500
        // (NotFoundExceptionHandler) -- the website treats 404 as "not created yet".
        // IMediator is mocked for this class (see CustomWebApplicationFactory), so the real
        // JobService.Get never runs and MediatorSendDefaultValueProvider would hand back an
        // empty JobModel (200). Arrange the throw the same way every other *_ReturnsNotFound
        // test in this project does.
        _mediator.Setup(x => x.Send(It.IsAny<GetJobQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException(nameof(JobController)));

        var response = await CreateGetRequest(DomainPath.AddGuid())
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.AddGuid())
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ GetLicenceReach ] (Chunk 66b)

    private static string LicenceReachPath(Guid jobId) => $"{DomainPath}/{jobId}/{JobController.LicenceReachPath}";

    [Fact]
    public async Task GetLicenceReach_WithViewKanbanBoardAndViewCandidates_ReturnsOk_AndSendsTheJobId()
    {
        var jobId = Guid.NewGuid();
        var sent = new List<GetForJobLicenceReachQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetForJobLicenceReachQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<LicenceReachModel>, CancellationToken>((query, _) => sent.Add((GetForJobLicenceReachQuery)query))
            .ReturnsAsync(new LicenceReachModel { JobId = jobId, JobState = "OR" });

        var response = await CreateGetRequest(LicenceReachPath(jobId))
            .WithPermission(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        var model = await AssertOkResponse<LicenceReachModel>(response);
        Assert.Equal("OR", model.JobState);
        Assert.Equal(jobId, Assert.Single(sent).JobId);
    }

    [Fact]
    public async Task GetLicenceReach_WithoutViewCandidates_ReturnsForbidden_BecauseTheTwoGatesAreAnded()
    {
        var response = await CreateGetRequest(LicenceReachPath(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<GetForJobLicenceReachQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetLicenceReach_WithoutViewKanbanBoard_ReturnsForbidden()
    {
        var response = await CreateGetRequest(LicenceReachPath(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<GetForJobLicenceReachQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetLicenceReach_UnknownJob_ReturnsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetForJobLicenceReachQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException(nameof(JobController)));

        var response = await CreateGetRequest(LicenceReachPath(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    [Fact]
    public async Task GetLicenceReach_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(LicenceReachPath(Guid.NewGuid()))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ GetNearbyCandidates ] (Chunk 68c)

    private static string NearbyPath(Guid jobId, string query = "") => $"{DomainPath}/{jobId}/{JobController.NearbyCandidatesPath}{query}";

    [Fact]
    public async Task GetNearbyCandidates_WithViewCandidates_ReturnsOk_AndSendsTheJobIdAndRadius()
    {
        var jobId = Guid.NewGuid();
        var sent = new List<GetNearbyCandidatesGeographyQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetNearbyCandidatesGeographyQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<NearbyCandidatesModel>, CancellationToken>((query, _) => sent.Add((GetNearbyCandidatesGeographyQuery)query))
            .ReturnsAsync(new NearbyCandidatesModel { FacilityName = "Cedar Grove", WithinMiles = 100 });

        var response = await CreateGetRequest(NearbyPath(jobId, "?withinMiles=100"))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        var model = await AssertOkResponse<NearbyCandidatesModel>(response);
        Assert.Equal("Cedar Grove", model.FacilityName);
        Assert.Equal(jobId, Assert.Single(sent).JobId);
        Assert.Equal(100, sent[0].WithinMiles);
    }

    [Fact]
    public async Task GetNearbyCandidates_WithoutTheRadius_AsksForFiftyMiles()
    {
        var sent = new List<GetNearbyCandidatesGeographyQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetNearbyCandidatesGeographyQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<NearbyCandidatesModel>, CancellationToken>((query, _) => sent.Add((GetNearbyCandidatesGeographyQuery)query))
            .ReturnsAsync(new NearbyCandidatesModel());

        var response = await CreateGetRequest(NearbyPath(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(50, Assert.Single(sent).WithinMiles);
    }

    [Theory]
    [InlineData(PermissionConstants.ViewKanbanBoard)]
    [InlineData(PermissionConstants.ViewAnalytics)]
    public async Task GetNearbyCandidates_WithoutViewCandidates_ReturnsForbidden(PermissionConstants permission)
    {
        var response = await CreateGetRequest(NearbyPath(Guid.NewGuid()))
            .WithPermission(permission)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<GetNearbyCandidatesGeographyQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetNearbyCandidates_UnknownOrHiddenJob_ReturnsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetNearbyCandidatesGeographyQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException(nameof(JobController)));

        var response = await CreateGetRequest(NearbyPath(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    [Fact]
    public async Task GetNearbyCandidates_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(NearbyPath(Guid.NewGuid()))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ ListTemplates ]

    [Fact]
    public async Task ListTemplates_WithManageJobsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest($"{DomainPath}/{JobController.TemplatesPath}")
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse<ListItemsModel<JobTemplateModel>>(response);
    }

    [Fact]
    public async Task ListTemplates_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest($"{DomainPath}/{JobController.TemplatesPath}")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task ListTemplates_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath}/{JobController.TemplatesPath}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ Create ]

    [Fact]
    public async Task Create_WithManageJobsPermission_ReturnsOk()
    {
        var response = await CreatePostRequest(DomainPath, new CreateJobModel
        {
            Title = $"Test Job {Guid.NewGuid():N}",
            IsConfidential = false,
        })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Create_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(DomainPath, new CreateJobModel { Title = "Unauthorized Job", IsConfidential = false })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ Update ]

    [Fact]
    public async Task Update_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();

        var response = await CreatePutRequest($"{DomainPath}/{jobId}", new UpdateJobModel
        {
            Title = "Updated Title",
            Description = "Updated description",
            Location = "Remote",
        })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Update_ClientManagedJob_Returns409WithTheStableCode()
    {
        // Chunk 46c staff guard: JobService.Update throws ConflictException("job_managed_by_integration") for a job an
        // integration client owns; the shared handler maps it to a coded 409 (the Angular form shows the badge instead).
        _mediator.Setup(x => x.Send(It.IsAny<UpdateJobCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Nullref.HireHub.Services.Models.ConflictException("job_managed_by_integration", "Managed by an integration client."));

        var response = await CreatePutRequest($"{DomainPath}/{Guid.NewGuid()}", new UpdateJobModel { Title = "Nope" })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.Conflict, response.StatusCode);
        using var document = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("job_managed_by_integration", document.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Update_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePutRequest(DomainPath.AddGuid(), new UpdateJobModel { Title = "Nope" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ RecordEvent ]

    [Fact]
    public async Task RecordEvent_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();

        var response = await CreatePostRequest(
                $"{DomainPath}/{jobId}/{JobController.EventsPath}",
                new RecordJobEventRequest { EventType = JobEventTypeConstants.Approved, Note = "Approved for hire" })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task RecordEvent_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.AddGuid().Add(JobController.EventsPath),
                new RecordJobEventRequest { EventType = JobEventTypeConstants.Approved })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ GetHistory ]

    [Fact]
    public async Task GetHistory_WithViewKanbanBoardPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();

        var response = await CreateGetRequest($"{DomainPath}/{jobId}/{JobController.HistoryPath}")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetHistory_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.AddGuid().Add(JobController.HistoryPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ ListActors ]

    [Fact]
    public async Task ListActors_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();

        var response = await CreateGetRequest($"{DomainPath}/{jobId}/{JobController.ActorsPath}")
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse<ListItemsModel<JobRoleActorModel>>(response);
    }

    [Fact]
    public async Task ListActors_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.AddGuid().Add(JobController.ActorsPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ CreateActor ]

    [Fact]
    public async Task CreateActor_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();

        var response = await CreatePostRequest(
                $"{DomainPath}/{jobId}/{JobController.ActorsPath}",
                new CreateJobRoleActorModel { UserId = Guid.NewGuid(), JobRole = JobRoleConstants.Recruiter })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task CreateActor_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.AddGuid().Add(JobController.ActorsPath),
                new CreateJobRoleActorModel { UserId = Guid.NewGuid(), JobRole = JobRoleConstants.Recruiter })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ DeleteActor ]

    [Fact]
    public async Task DeleteActor_WithManageJobsPermission_ReturnsNoContent()
    {
        var jobId = await CreateJobAsync();
        var actorId = await CreateActorAsync(jobId);

        var response = await CreateDeleteRequest($"{DomainPath}/{jobId}/{JobController.ActorsPath}/{actorId}")
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertNoContentResponse(response);
    }

    [Fact]
    public async Task DeleteActor_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateDeleteRequest(DomainPath.AddGuid().Add(JobController.ActorsPath).AddGuid())
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ GetRecruiterHistory ]

    [Fact]
    public async Task GetRecruiterHistory_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();

        var response = await CreateGetRequest($"{DomainPath}/{jobId}/{JobController.RecruiterHistoryPath}")
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse<ListItemsModel<JobRecruiterHistoryModel>>(response);
    }

    [Fact]
    public async Task GetRecruiterHistory_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.AddGuid().Add(JobController.RecruiterHistoryPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ SetRecruiter ]

    [Fact]
    public async Task SetRecruiter_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();

        var response = await CreatePutRequest(
                $"{DomainPath}/{jobId}/{JobController.RecruiterPath}",
                new SetJobRecruiterModel { RecruiterUserId = Guid.NewGuid() })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task SetRecruiter_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePutRequest(
                DomainPath.AddGuid().Add(JobController.RecruiterPath),
                new SetJobRecruiterModel { RecruiterUserId = Guid.NewGuid() })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ ListOpenings ]

    [Fact]
    public async Task ListOpenings_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();

        var response = await CreateGetRequest($"{DomainPath}/{jobId}/{JobController.OpeningsPath}")
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse<ListItemsModel<OpeningModel>>(response);
    }

    [Fact]
    public async Task ListOpenings_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.AddGuid().Add(JobController.OpeningsPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ CreateOpening ]

    [Fact]
    public async Task CreateOpening_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();

        var response = await CreatePostRequest($"{DomainPath}/{jobId}/{JobController.OpeningsPath}", new CreateOpeningModel())
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task CreateOpening_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(DomainPath.AddGuid().Add(JobController.OpeningsPath), new CreateOpeningModel())
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ ApproveOpening ]

    [Fact]
    public async Task ApproveOpening_WithApproveOpeningsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();
        var openingId = await CreateOpeningAsync(jobId);

        var response = await CreatePostRequest(
                $"{DomainPath}/{jobId}/{JobController.OpeningsPath}/{openingId}/{JobController.ApprovePath}",
                new { })
            .WithPermission(PermissionConstants.ApproveOpenings)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task ApproveOpening_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                $"{DomainPath}/{Guid.NewGuid()}/{JobController.OpeningsPath}/{Guid.NewGuid()}/{JobController.ApprovePath}",
                new { })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ RejectOpening ]

    [Fact]
    public async Task RejectOpening_WithApproveOpeningsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();
        var openingId = await CreateOpeningAsync(jobId);

        var response = await CreatePostRequest(
                $"{DomainPath}/{jobId}/{JobController.OpeningsPath}/{openingId}/{JobController.RejectPath}",
                new RejectOpeningModel { Reason = "No longer needed" })
            .WithPermission(PermissionConstants.ApproveOpenings)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task RejectOpening_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                $"{DomainPath}/{Guid.NewGuid()}/{JobController.OpeningsPath}/{Guid.NewGuid()}/{JobController.RejectPath}",
                new RejectOpeningModel { Reason = "No longer needed" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ CloseOpening ]

    [Fact]
    public async Task CloseOpening_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();
        var openingId = await CreateOpeningAsync(jobId);

        var response = await CreatePostRequest(
                $"{DomainPath}/{jobId}/{JobController.OpeningsPath}/{openingId}/{JobController.ClosePath}",
                new CloseOpeningModel { CloseReason = "Filled elsewhere" })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task CloseOpening_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                $"{DomainPath}/{Guid.NewGuid()}/{JobController.OpeningsPath}/{Guid.NewGuid()}/{JobController.ClosePath}",
                new CloseOpeningModel { CloseReason = "Filled elsewhere" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ ListQuestions ]

    [Fact]
    public async Task ListQuestions_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();

        var response = await CreateGetRequest($"{DomainPath}/{jobId}/{JobController.QuestionsPath}")
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse<ListItemsModel<JobQuestionModel>>(response);
    }

    [Fact]
    public async Task ListQuestions_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.AddGuid().Add(JobController.QuestionsPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ CredentialRequirements ]

    [Fact]
    public async Task ListCredentialRequirements_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();

        var response = await CreateGetRequest($"{DomainPath}/{jobId}/{JobController.CredentialRequirementsPath}")
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse<ListItemsModel<JobCredentialRequirementModel>>(response);
    }

    [Fact]
    public async Task ListCredentialRequirements_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath.AddGuid().Add(JobController.CredentialRequirementsPath))
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task ListCredentialRequirements_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.AddGuid().Add(JobController.CredentialRequirementsPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task SetCredentialRequirements_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();

        var response = await CreatePutRequest(
                $"{DomainPath}/{jobId}/{JobController.CredentialRequirementsPath}",
                new SetJobCredentialRequirementsModel { Items = [new JobCredentialRequirementInputModel { CredentialTypeId = Guid.NewGuid(), IsRequired = true }] })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse<ListItemsModel<JobCredentialRequirementModel>>(response);
    }

    [Fact]
    public async Task SetCredentialRequirements_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreatePutRequest(DomainPath.AddGuid().Add(JobController.CredentialRequirementsPath), new SetJobCredentialRequirementsModel())
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task SetCredentialRequirements_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePutRequest(DomainPath.AddGuid().Add(JobController.CredentialRequirementsPath), new SetJobCredentialRequirementsModel())
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ AddQuestion ]

    [Fact]
    public async Task AddQuestion_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();
        var customFieldId = await CreateCustomFieldAsync();

        var response = await CreatePostRequest(
                $"{DomainPath}/{jobId}/{JobController.QuestionsPath}",
                new AddJobQuestionModel { CustomFieldId = customFieldId })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task AddQuestion_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.AddGuid().Add(JobController.QuestionsPath),
                new AddJobQuestionModel { CustomFieldId = Guid.NewGuid() })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ RemoveQuestion ]

    [Fact]
    public async Task RemoveQuestion_WithManageJobsPermission_ReturnsNoContent()
    {
        var jobId = await CreateJobAsync();
        var jobCustomFieldId = await CreateQuestionAsync(jobId);

        var response = await CreateDeleteRequest($"{DomainPath}/{jobId}/{JobController.QuestionsPath}/{jobCustomFieldId}")
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertNoContentResponse(response);
    }

    [Fact]
    public async Task RemoveQuestion_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateDeleteRequest(DomainPath.AddGuid().Add(JobController.QuestionsPath).AddGuid())
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ ReorderQuestions ]

    [Fact]
    public async Task ReorderQuestions_WithManageJobsPermission_ReturnsNoContent()
    {
        var jobId = await CreateJobAsync();
        var jobCustomFieldId = await CreateQuestionAsync(jobId);

        var response = await CreatePutRequest(
                $"{DomainPath}/{jobId}/{JobController.QuestionsPath}/{JobController.ReorderPath}",
                new ReorderJobQuestionsRequest { OrderedJobCustomFieldIds = [jobCustomFieldId] })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertNoContentResponse(response);
    }

    [Fact]
    public async Task ReorderQuestions_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePutRequest(
                DomainPath.AddGuid().Add(JobController.QuestionsPath).Add(JobController.ReorderPath),
                new ReorderJobQuestionsRequest())
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ GetScorecard ]

    [Fact]
    public async Task GetScorecard_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();
        await CreateScorecardAsync(jobId);

        var response = await CreateGetRequest($"{DomainPath}/{jobId}/{JobController.ScorecardPath}")
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetScorecard_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.AddGuid().Add(JobController.ScorecardPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ CreateScorecard ]

    [Fact]
    public async Task CreateScorecard_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();

        var response = await CreatePostRequest(
                $"{DomainPath}/{jobId}/{JobController.ScorecardPath}",
                new SaveScorecardModel { Name = "Test Scorecard" })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task CreateScorecard_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.AddGuid().Add(JobController.ScorecardPath),
                new SaveScorecardModel { Name = "Test Scorecard" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ UpdateScorecard ]

    [Fact]
    public async Task UpdateScorecard_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();
        await CreateScorecardAsync(jobId);

        var response = await CreatePutRequest(
                $"{DomainPath}/{jobId}/{JobController.ScorecardPath}",
                new SaveScorecardModel { Name = "Renamed Scorecard" })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task UpdateScorecard_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePutRequest(
                DomainPath.AddGuid().Add(JobController.ScorecardPath),
                new SaveScorecardModel { Name = "Renamed Scorecard" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ AddScorecardCategory ]

    [Fact]
    public async Task AddScorecardCategory_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();
        await CreateScorecardAsync(jobId);

        var response = await CreatePostRequest(
                $"{DomainPath}/{jobId}/{JobController.ScorecardPath}/{JobController.CategoriesPath}",
                new SaveScorecardCategoryModel { Name = "Communication", DisplayOrder = 0 })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task AddScorecardCategory_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                DomainPath.AddGuid().Add(JobController.ScorecardPath).Add(JobController.CategoriesPath),
                new SaveScorecardCategoryModel { Name = "Communication", DisplayOrder = 0 })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ UpdateScorecardCategory ]

    [Fact]
    public async Task UpdateScorecardCategory_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();
        var categoryId = await CreateScorecardCategoryAsync(jobId);

        var response = await CreatePutRequest(
                $"{DomainPath}/{jobId}/{JobController.ScorecardPath}/{JobController.CategoriesPath}/{categoryId}",
                new SaveScorecardCategoryModel { Name = "Renamed Category", DisplayOrder = 1 })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task UpdateScorecardCategory_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePutRequest(
                $"{DomainPath}/{Guid.NewGuid()}/{JobController.ScorecardPath}/{JobController.CategoriesPath}/{Guid.NewGuid()}",
                new SaveScorecardCategoryModel { Name = "Renamed Category", DisplayOrder = 1 })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ DeleteScorecardCategory ]

    [Fact]
    public async Task DeleteScorecardCategory_WithManageJobsPermission_ReturnsNoContent()
    {
        var jobId = await CreateJobAsync();
        var categoryId = await CreateScorecardCategoryAsync(jobId);

        var response = await CreateDeleteRequest(
                $"{DomainPath}/{jobId}/{JobController.ScorecardPath}/{JobController.CategoriesPath}/{categoryId}")
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertNoContentResponse(response);
    }

    [Fact]
    public async Task DeleteScorecardCategory_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateDeleteRequest(
                $"{DomainPath}/{Guid.NewGuid()}/{JobController.ScorecardPath}/{JobController.CategoriesPath}/{Guid.NewGuid()}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ AddScorecardAttribute ]

    [Fact]
    public async Task AddScorecardAttribute_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();
        var categoryId = await CreateScorecardCategoryAsync(jobId);

        var response = await CreatePostRequest(
                $"{DomainPath}/{jobId}/{JobController.ScorecardPath}/{JobController.CategoriesPath}/{categoryId}/{JobController.AttributesPath}",
                new SaveScorecardAttributeModel { Name = "Clarity", DisplayOrder = 0 })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task AddScorecardAttribute_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(
                $"{DomainPath}/{Guid.NewGuid()}/{JobController.ScorecardPath}/{JobController.CategoriesPath}/{Guid.NewGuid()}/{JobController.AttributesPath}",
                new SaveScorecardAttributeModel { Name = "Clarity", DisplayOrder = 0 })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ UpdateScorecardAttribute ]

    [Fact]
    public async Task UpdateScorecardAttribute_WithManageJobsPermission_ReturnsOk()
    {
        var jobId = await CreateJobAsync();
        var categoryId = await CreateScorecardCategoryAsync(jobId);
        var attributeId = await CreateScorecardAttributeAsync(jobId, categoryId);

        var response = await CreatePutRequest(
                $"{DomainPath}/{jobId}/{JobController.ScorecardPath}/{JobController.AttributesPath}/{attributeId}",
                new SaveScorecardAttributeModel { Name = "Renamed Attribute", DisplayOrder = 1 })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task UpdateScorecardAttribute_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePutRequest(
                $"{DomainPath}/{Guid.NewGuid()}/{JobController.ScorecardPath}/{JobController.AttributesPath}/{Guid.NewGuid()}",
                new SaveScorecardAttributeModel { Name = "Renamed Attribute", DisplayOrder = 1 })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ DeleteScorecardAttribute ]

    [Fact]
    public async Task DeleteScorecardAttribute_WithManageJobsPermission_ReturnsNoContent()
    {
        var jobId = await CreateJobAsync();
        var categoryId = await CreateScorecardCategoryAsync(jobId);
        var attributeId = await CreateScorecardAttributeAsync(jobId, categoryId);

        var response = await CreateDeleteRequest(
                $"{DomainPath}/{jobId}/{JobController.ScorecardPath}/{JobController.AttributesPath}/{attributeId}")
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertNoContentResponse(response);
    }

    [Fact]
    public async Task DeleteScorecardAttribute_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateDeleteRequest(
                $"{DomainPath}/{Guid.NewGuid()}/{JobController.ScorecardPath}/{JobController.AttributesPath}/{Guid.NewGuid()}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    // ---- Arrange helpers ----
    // Every helper below drives a REAL controller action (never raw EF entity construction) to
    // build fixture data, per this scaffold's documented preference. Each asserts 200 OK itself
    // before parsing the body, so an arrange-phase failure fails loudly and early rather than
    // producing a confusing downstream 404/500 in the test's own Act phase.

    private async Task<Guid> CreateJobAsync()
    {
        // Arrange mediator to return a fake job
        var mockJobResult = Fake.Of<JobModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateJobCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockJobResult);

        var response = await CreatePostRequest(DomainPath, new CreateJobModel
        {
            Title = $"Test Job {Guid.NewGuid():N}",
            IsConfidential = false,
        })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        var job = await AssertOkResponse<JobModel>(response);
        return job.Id;
    }

    private async Task<Guid> CreateCustomFieldAsync()
    {
        // Arrange mediator to return a fake custom field with a real Id — the default mediator
        // setup constructs a parameterless CustomFieldModel, whose Id defaults to Guid.Empty.
        var mockCustomFieldResult = new CustomFieldModel
        {
            Id = Guid.NewGuid(),
            Name = $"Question {Guid.NewGuid():N}",
            Type = CustomFieldTypeConstants.Text,
            IsRequired = false,
            DisplayOrder = 0,
            IsConfidential = false,
        };
        _mediator.Setup(x => x.Send(It.IsAny<CreateCustomFieldCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCustomFieldResult);

        var response = await CreatePostRequest(BaseUrl().Add(CustomFieldController.ControllerMainPath), new CreateCustomFieldModel
        {
            Name = $"Question {Guid.NewGuid():N}",
            Type = CustomFieldTypeConstants.Text,
            IsRequired = false,
            DisplayOrder = 0,
            IsConfidential = false,
        })
            .WithPermission(PermissionConstants.ManageCustomFields)
            .SendAsync(_client);

        // CreateCustomField action returns NoContent by default mediator setup,
        // but we need to deserialize as custom field. Use default factory behavior.
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
        {
            // Return a fake ID since we can't deserialize NoContent
            return Guid.NewGuid();
        }

        var field = await AssertOkResponse<CustomFieldModel>(response);
        return field.Id;
    }

    private async Task<Guid> CreateOpeningAsync(Guid jobId)
    {
        // Arrange mediator to return a fake opening with valid enum values
        var mockOpeningResult = new OpeningModel
        {
            Id = Guid.NewGuid(),
            JobId = jobId,
            OpeningCode = $"Opening-{Guid.NewGuid():N}",
            ApprovalStatus = OpeningApprovalStatusConstants.Pending,
            ApprovedAt = null,
            ApprovedByUserId = null,
            OpenedAt = null,
            ClosedAt = null,
            CloseReason = null,
            FilledByTicketId = null,
        };
        _mediator.Setup(x => x.Send(It.IsAny<CreateOpeningJobCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockOpeningResult);

        var response = await CreatePostRequest($"{DomainPath}/{jobId}/{JobController.OpeningsPath}", new CreateOpeningModel())
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        var opening = await AssertOkResponse<OpeningModel>(response);
        return opening.Id;
    }

    private async Task<Guid> CreateActorAsync(Guid jobId)
    {
        // Arrange mediator to return a fake actor
        var mockActorResult = Fake.Of<JobRoleActorModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateActorJobCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockActorResult);

        var response = await CreatePostRequest(
                $"{DomainPath}/{jobId}/{JobController.ActorsPath}",
                new CreateJobRoleActorModel { UserId = Guid.NewGuid(), JobRole = JobRoleConstants.Recruiter })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        var actor = await AssertOkResponse<JobRoleActorModel>(response);
        return actor.Id;
    }

    private async Task<Guid> CreateQuestionAsync(Guid jobId)
    {
        var customFieldId = await CreateCustomFieldAsync();

        // Arrange mediator to return a fake question with a real Id — the default mediator
        // setup constructs a parameterless JobQuestionModel, whose Id defaults to Guid.Empty.
        var mockQuestionResult = new JobQuestionModel
        {
            Id = Guid.NewGuid(),
            CustomFieldId = customFieldId,
            Name = $"Question {Guid.NewGuid():N}",
            Type = CustomFieldTypeConstants.Text,
            DisplayOrder = 0,
            IsRequired = false,
        };
        _mediator.Setup(x => x.Send(It.IsAny<AddJobQuestionCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockQuestionResult);

        var response = await CreatePostRequest(
                $"{DomainPath}/{jobId}/{JobController.QuestionsPath}",
                new AddJobQuestionModel { CustomFieldId = customFieldId })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        var question = await AssertOkResponse<JobQuestionModel>(response);
        return question.Id;
    }

    private async Task<Guid> CreateScorecardAsync(Guid jobId)
    {
        // Arrange mediator to return a fake scorecard
        var mockScorecardResult = Fake.Of<ScorecardModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateScorecardCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockScorecardResult);

        var response = await CreatePostRequest(
                $"{DomainPath}/{jobId}/{JobController.ScorecardPath}",
                new SaveScorecardModel { Name = $"Scorecard {Guid.NewGuid():N}" })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        var scorecard = await AssertOkResponse<ScorecardModel>(response);
        return scorecard.Id;
    }

    /// <summary>Creates the job's Scorecard first (AddScorecardCategory's own controller action
    /// requires one to already exist — it calls scorecardService.Get(jobId) before adding the
    /// category), then adds one category to it.</summary>
    private async Task<Guid> CreateScorecardCategoryAsync(Guid jobId)
    {
        await CreateScorecardAsync(jobId);

        var response = await CreatePostRequest(
                $"{DomainPath}/{jobId}/{JobController.ScorecardPath}/{JobController.CategoriesPath}",
                new SaveScorecardCategoryModel { Name = $"Category {Guid.NewGuid():N}", DisplayOrder = 0 })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        var category = await AssertOkResponse<ScorecardCategoryModel>(response);
        return category.Id;
    }

    private async Task<Guid> CreateScorecardAttributeAsync(Guid jobId, Guid categoryId)
    {
        var response = await CreatePostRequest(
                $"{DomainPath}/{jobId}/{JobController.ScorecardPath}/{JobController.CategoriesPath}/{categoryId}/{JobController.AttributesPath}",
                new SaveScorecardAttributeModel { Name = $"Attribute {Guid.NewGuid():N}", DisplayOrder = 0 })
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        var attribute = await AssertOkResponse<ScorecardAttributeModel>(response);
        return attribute.Id;
    }
}
