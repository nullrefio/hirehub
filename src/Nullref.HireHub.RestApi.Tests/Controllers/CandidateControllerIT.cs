using System.Net.Http.Headers;
using System.Text;
using MediatR;
using Moq;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Commands;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Queries;
using Nullref.HireHub.Services.Core.Features.Geography.Models;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Covers CandidateController — the largest controller in this batch (16 actions: CRUD,
/// timeline, notes, tags, resume upload/download, bulk tag/import, source history, refer). Every
/// action is gated by PermissionConstants.ViewCandidates (reads) or EditCandidates (writes)
/// except Refer, which is deliberately [Authorize] + [HasPermissionSkipValidate] with NO
/// permission required (see the controller's own doc comment) — Refer therefore gets a happy-path
/// and a 401 test but no 403 test, per this batch's explicit instructions.
///
/// NOTE: UploadResume/GetResume go through DocumentStorage into the Nullref S3 fake for real
/// (a per-factory-instance fake folder under the OS temp directory — see CustomWebApplicationFactory's
/// "FakeAws" config; appsettings.json ships FakeAws false, so without it those tests would try real AWS).</summary>
public class CandidateControllerIT : IntegrationTestBase
{
    public CandidateControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(CandidateController.ControllerMainPath);

    private async Task<Guid> CreateCandidateAsync(string firstName = "Jane", string lastName = "Doe", string? source = null)
    {
        var response = await CreatePostRequest(DomainPath, new CreateCandidateModel
        {
            FirstName = firstName,
            LastName = lastName,
            Source = source,
        })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        var json = await AssertOkResponse(response);
        return json.ToObject<CandidateModel>()!.Id;
    }

    private static MultipartFormDataContent CreateResumeMultipartContent(string fileName = "resume.pdf", string contentType = "application/pdf")
    {
        var content = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(Encoding.UTF8.GetBytes("%PDF-1.4 fake resume content for integration tests."));
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        content.Add(fileContent, "file", fileName);
        return content;
    }

    private static MultipartFormDataContent CreateImportCsvMultipartContent(string csv)
    {
        var content = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(fileContent, "file", "candidates.csv");
        return content;
    }

    #region [ List ]

    [Fact]
    public async Task List_WithViewCandidatesPermission_ReturnsOk()
    {
        // Arrange
        var mockResult = Fake.PagedOf<CandidateModel>(10, 17);
        _mediator.Setup(x => x.Send(It.IsAny<ListCandidateQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        // Act
        var response = await CreateGetRequest(DomainPath.AddQuery("InTalentPoolOnly", "false"))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        // Assert
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task List_PassesTheLicensedInFilterOn_Chunk53c()
    {
        var sent = new List<ListCandidateQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListCandidateQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<PaginatedResponseModel<CandidateModel>>, CancellationToken>((query, _) => sent.Add((ListCandidateQuery)query))
            .ReturnsAsync(Fake.PagedOf<CandidateModel>(10, 1));

        var response = await CreateGetRequest($"{DomainPath.AddQuery("InTalentPoolOnly", "false")}&licensedIn=TX,OR")
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal("TX,OR", Assert.Single(sent).Query.LicensedIn);
    }

    [Fact]
    public async Task List_PassesTheBenchFiltersOn_Chunk66a()
    {
        var sent = new List<ListCandidateQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListCandidateQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<PaginatedResponseModel<CandidateModel>>, CancellationToken>((query, _) => sent.Add((ListCandidateQuery)query))
            .ReturnsAsync(Fake.PagedOf<CandidateModel>(10, 1));

        var response = await CreateGetRequest($"{DomainPath.AddQuery("InTalentPoolOnly", "false")}&availableWithinDays=30&specialty=Critical%20Care%20(ICU)&benchState=TX")
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent).Query;
        Assert.Equal(30, query.AvailableWithinDays);
        Assert.Equal("Critical Care (ICU)", query.Specialty);
        Assert.Equal("TX", query.BenchState);
    }

    [Fact]
    public async Task List_PassesTheRadiusFilterOn_Chunk68c()
    {
        var sent = new List<ListCandidateQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListCandidateQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<PaginatedResponseModel<CandidateModel>>, CancellationToken>((query, _) => sent.Add((ListCandidateQuery)query))
            .ReturnsAsync(Fake.PagedOf<CandidateModel>(10, 1));
        var facilityId = Guid.NewGuid();

        var response = await CreateGetRequest($"{DomainPath.AddQuery("InTalentPoolOnly", "false")}&nearFacilityId={facilityId}&withinMiles=50")
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);
        var zipResponse = await CreateGetRequest($"{DomainPath.AddQuery("InTalentPoolOnly", "false")}&nearZip=97201&withinMiles=25")
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        await AssertOkResponse(zipResponse);
        Assert.Equal(facilityId, sent[0].Query.NearFacilityId);
        Assert.Equal(50, sent[0].Query.WithinMiles);
        Assert.Equal("97201", sent[1].Query.NearZip);
        Assert.Equal(25, sent[1].Query.WithinMiles);
    }

    [Fact]
    public async Task List_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.AddQuery("InTalentPoolOnly", "false"))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task List_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath.AddQuery("InTalentPoolOnly", "false"))
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ Get ]

    [Fact]
    public async Task Get_WithViewCandidatesPermission_ReturnsOk()
    {
        // Arrange
        var id = Guid.NewGuid();
        var mockResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<GetCandidateQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        // Act
        var response = await CreateGetRequest(DomainPath.Add(id))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        // Assert
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreateGetRequest(DomainPath.Add(id))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Get_WithWrongPermission_ReturnsForbidden()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreateGetRequest(DomainPath.Add(id))
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ Create ]

    [Fact]
    public async Task Create_WithEditCandidatesPermission_ReturnsOk()
    {
        // Arrange
        var mockResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        // Act
        var response = await CreatePostRequest(DomainPath, new CreateCandidateModel { FirstName = "John", LastName = "Smith" })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        // Assert
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Create_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(DomainPath, new CreateCandidateModel { FirstName = "John", LastName = "Smith" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Create_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreatePostRequest(DomainPath, new CreateCandidateModel { FirstName = "John", LastName = "Smith" })
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ Update ]

    [Fact]
    public async Task Update_WithEditCandidatesPermission_ReturnsOk()
    {
        // Arrange
        var id = Guid.NewGuid();
        var mockResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<UpdateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        // Act
        var response = await CreatePutRequest(DomainPath.Add(id), new UpdateCandidateModel { FirstName = "Janet", LastName = "Doe" })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        // Assert
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Update_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreatePutRequest(DomainPath.Add(id), new UpdateCandidateModel { FirstName = "Janet", LastName = "Doe" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Update_WithWrongPermission_ReturnsForbidden()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreatePutRequest(DomainPath.Add(id), new UpdateCandidateModel { FirstName = "Janet", LastName = "Doe" })
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ GetSourceHistory ]

    [Fact]
    public async Task GetSourceHistory_WithViewCandidatesPermission_ReturnsOk()
    {
        // Arrange
        var id = Guid.NewGuid();
        var mockResult = Fake.Of<ListItemsModel<CandidateSourceHistoryModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<GetSourceHistoryCandidateQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        // Act
        var response = await CreateGetRequest(DomainPath.Add(id).Add(CandidateController.SourceHistoryPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        // Assert
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetSourceHistory_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync(source: "LinkedIn");

        var response = await CreateGetRequest(DomainPath.Add(id).Add(CandidateController.SourceHistoryPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetSourceHistory_WithWrongPermission_ReturnsForbidden()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync(source: "LinkedIn");

        var response = await CreateGetRequest(DomainPath.Add(id).Add(CandidateController.SourceHistoryPath))
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ UpdateHomeLocation (Chunk 68a) ]

    [Fact]
    public async Task UpdateHomeLocation_WithEditCandidatesPermission_ReturnsOk_AndSendsTheCommand()
    {
        var sent = new List<SetHomeLocationCandidateCommand>();
        _mediator.Setup(x => x.Send(It.IsAny<SetHomeLocationCandidateCommand>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<CandidateModel>, CancellationToken>((command, _) => sent.Add((SetHomeLocationCandidateCommand)command))
            .ReturnsAsync(Fake.Of<CandidateModel>());
        var id = Guid.NewGuid();

        var response = await CreatePutRequest(DomainPath.Add(id).Add(CandidateController.HomeLocationPath), new SetCandidateHomeLocationModel { HomeCity = "Gresham", HomeState = "OR", HomePostalCode = "97030" })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var command = Assert.Single(sent);
        Assert.Equal(id, command.CandidateId);
        Assert.Equal("97030", command.Model.HomePostalCode);
    }

    [Fact]
    public async Task UpdateHomeLocation_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePutRequest(DomainPath.Add(Guid.NewGuid()).Add(CandidateController.HomeLocationPath), new SetCandidateHomeLocationModel { HomePostalCode = "97030" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Theory]
    [InlineData(PermissionConstants.ViewCandidates)]
    [InlineData(PermissionConstants.ManageOutcomeReasons)]
    public async Task UpdateHomeLocation_WithoutEditCandidates_ReturnsForbidden(PermissionConstants permission)
    {
        var response = await CreatePutRequest(DomainPath.Add(Guid.NewGuid()).Add(CandidateController.HomeLocationPath), new SetCandidateHomeLocationModel { HomePostalCode = "97030" })
            .WithPermission(permission)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ SetSource ]

    [Fact]
    public async Task SetSource_WithEditCandidatesPermission_ReturnsOk()
    {
        // Arrange
        var id = Guid.NewGuid();
        var mockResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<SetSourceCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        // Act
        var response = await CreatePutRequest(DomainPath.Add(id).Add(CandidateController.SourcePath), new SetCandidateSourceModel { Source = "Referral" })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        // Assert
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task SetSource_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreatePutRequest(DomainPath.Add(id).Add(CandidateController.SourcePath), new SetCandidateSourceModel { Source = "Referral" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task SetSource_WithWrongPermission_ReturnsForbidden()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreatePutRequest(DomainPath.Add(id).Add(CandidateController.SourcePath), new SetCandidateSourceModel { Source = "Referral" })
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ GetTimeline ]

    [Fact]
    public async Task GetTimeline_WithViewCandidatesPermission_ReturnsOk()
    {
        // Arrange
        var id = Guid.NewGuid();
        var mockResult = Fake.Of<ListItemsModel<CandidateTimelineEventModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<GetTimelineCandidateQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        // Act
        var response = await CreateGetRequest(DomainPath.Add(id).Add(CandidateController.TimelinePath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        // Assert
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetTimeline_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreateGetRequest(DomainPath.Add(id).Add(CandidateController.TimelinePath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetTimeline_WithWrongPermission_ReturnsForbidden()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreateGetRequest(DomainPath.Add(id).Add(CandidateController.TimelinePath))
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ GetNotes ]

    [Fact]
    public async Task GetNotes_WithViewCandidatesPermission_ReturnsOk()
    {
        // Arrange
        var id = Guid.NewGuid();
        var mockResult = Fake.Of<ListItemsModel<CandidateNoteModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<GetNotesCandidateQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResult);

        // Act
        var response = await CreateGetRequest(DomainPath.Add(id).Add(CandidateController.NotesPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        // Assert
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetNotes_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreateGetRequest(DomainPath.Add(id).Add(CandidateController.NotesPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetNotes_WithWrongPermission_ReturnsForbidden()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreateGetRequest(DomainPath.Add(id).Add(CandidateController.NotesPath))
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ AddNote ]

    [Fact]
    public async Task AddNote_WithEditCandidatesPermission_ReturnsOk()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);
        var mockAddNoteResult = Fake.Of<CandidateNoteModel>();
        _mediator.Setup(x => x.Send(It.IsAny<AddNoteCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockAddNoteResult);

        var id = await CreateCandidateAsync();

        var response = await CreatePostRequest(DomainPath.Add(id).Add(CandidateController.NotesPath), new AddCandidateNoteModel { Body = "Strong technical interview." })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task AddNote_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreatePostRequest(DomainPath.Add(id).Add(CandidateController.NotesPath), new AddCandidateNoteModel { Body = "Strong technical interview." })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task AddNote_WithWrongPermission_ReturnsForbidden()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreatePostRequest(DomainPath.Add(id).Add(CandidateController.NotesPath), new AddCandidateNoteModel { Body = "Strong technical interview." })
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ AddTag ]

    [Fact]
    public async Task AddTag_WithEditCandidatesPermission_ReturnsOk()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);
        var mockAddTagResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<AddTagCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockAddTagResult);

        var id = await CreateCandidateAsync();

        var response = await CreatePostRequest(DomainPath.Add(id).Add(CandidateController.TagsPath), new AddCandidateTagModel { Tag = "senior" })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task AddTag_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreatePostRequest(DomainPath.Add(id).Add(CandidateController.TagsPath), new AddCandidateTagModel { Tag = "senior" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task AddTag_WithWrongPermission_ReturnsForbidden()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreatePostRequest(DomainPath.Add(id).Add(CandidateController.TagsPath), new AddCandidateTagModel { Tag = "senior" })
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ RemoveTag ]

    [Fact]
    public async Task RemoveTag_WithEditCandidatesPermission_ReturnsOk()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);
        var mockAddTagResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<AddTagCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockAddTagResult);
        var mockRemoveTagResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<RemoveTagCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockRemoveTagResult);

        var id = await CreateCandidateAsync();

        await CreatePostRequest(DomainPath.Add(id).Add(CandidateController.TagsPath), new AddCandidateTagModel { Tag = "senior" })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        var response = await CreateDeleteRequest(DomainPath.Add(id).Add(CandidateController.TagsPath).Add("senior"))
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        var json = await AssertOkResponse(response);
        var result = json.ToObject<CandidateModel>();
        Assert.DoesNotContain("senior", result!.Tags);
    }

    [Fact]
    public async Task RemoveTag_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreateDeleteRequest(DomainPath.Add(id).Add(CandidateController.TagsPath).Add("senior"))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task RemoveTag_WithWrongPermission_ReturnsForbidden()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreateDeleteRequest(DomainPath.Add(id).Add(CandidateController.TagsPath).Add("senior"))
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ UploadResume ]

    [Fact]
    public async Task UploadResume_WithEditCandidatesPermission_ReturnsOk()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);
        var mockUploadResult = Fake.Of<CandidateResumeUploadResultModel>();
        _mediator.Setup(x => x.Send(It.IsAny<UploadResumeCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockUploadResult);

        var id = await CreateCandidateAsync();

        var response = await CreateRequestMultipart(HttpMethod.Post, DomainPath.Add(id).Add(CandidateController.ResumePath), CreateResumeMultipartContent())
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task UploadResume_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreateRequestMultipart(HttpMethod.Post, DomainPath.Add(id).Add(CandidateController.ResumePath), CreateResumeMultipartContent())
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task UploadResume_WithWrongPermission_ReturnsForbidden()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreateRequestMultipart(HttpMethod.Post, DomainPath.Add(id).Add(CandidateController.ResumePath), CreateResumeMultipartContent())
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ GetResume ]

    [Fact]
    public async Task GetResume_WithViewCandidatesPermission_ReturnsOk()
    {
        // Arrange - GetResume calls GetCandidateQuery internally
        var mockCandidate = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<GetCandidateQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCandidate);

        var id = Guid.NewGuid();

        var response = await CreateGetRequest(DomainPath.Add(id).Add(CandidateController.ResumePath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        // GetResume returns a file or 404 if no resume; both are valid
        Assert.True(response.StatusCode == System.Net.HttpStatusCode.OK || response.StatusCode == System.Net.HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetResume_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreateGetRequest(DomainPath.Add(id).Add(CandidateController.ResumePath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetResume_WithWrongPermission_ReturnsForbidden()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);

        var id = await CreateCandidateAsync();

        var response = await CreateGetRequest(DomainPath.Add(id).Add(CandidateController.ResumePath))
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ BulkTag ]

    [Fact]
    public async Task BulkTag_WithEditCandidatesPermission_ReturnsOk()
    {
        // Arrange
        var mockCreateResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<CreateCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockCreateResult);
        var mockBulkTagResult = Fake.Of<ListItemsModel<BulkActionResultModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<BulkTagCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockBulkTagResult);

        var id1 = await CreateCandidateAsync(firstName: "Alice");
        var id2 = await CreateCandidateAsync(firstName: "Bob");

        var response = await CreatePostRequest(DomainPath.Add(CandidateController.BulkTagPath), new BulkTagModel
        {
            CandidateIds = [id1, id2],
            Tag = "bulk-tagged",
        })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        // BulkTag returns ListItemsModel<BulkActionResultModel>, so just verify OK response
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task BulkTag_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(DomainPath.Add(CandidateController.BulkTagPath), new BulkTagModel
        {
            CandidateIds = [Guid.NewGuid()],
            Tag = "bulk-tagged",
        })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task BulkTag_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreatePostRequest(DomainPath.Add(CandidateController.BulkTagPath), new BulkTagModel
        {
            CandidateIds = [Guid.NewGuid()],
            Tag = "bulk-tagged",
        })
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ Import ]

    [Fact]
    public async Task Import_WithEditCandidatesPermission_ReturnsOk()
    {
        // Arrange
        const string csv = "FirstName,LastName,Email,Phone,Source\nCasey,Import,casey.import@test.local,555-0100,CSV Import\n";
        var mockImportResult = Fake.Of<ListItemsModel<CsvImportRowResultModel>>();
        _mediator.Setup(x => x.Send(It.IsAny<ImportCsvCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockImportResult);

        var response = await CreateRequestMultipart(HttpMethod.Post, DomainPath.Add(CandidateController.ImportPath), CreateImportCsvMultipartContent(csv))
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        // Import returns ListItemsModel<CsvImportRowResultModel>, so just verify OK response
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Import_Unauthenticated_ReturnsUnauthorized()
    {
        const string csv = "FirstName,LastName,Email,Phone,Source\nCasey,Import,casey.import@test.local,555-0100,CSV Import\n";

        var response = await CreateRequestMultipart(HttpMethod.Post, DomainPath.Add(CandidateController.ImportPath), CreateImportCsvMultipartContent(csv))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Import_WithWrongPermission_ReturnsForbidden()
    {
        const string csv = "FirstName,LastName,Email,Phone,Source\nCasey,Import,casey.import@test.local,555-0100,CSV Import\n";

        var response = await CreateRequestMultipart(HttpMethod.Post, DomainPath.Add(CandidateController.ImportPath), CreateImportCsvMultipartContent(csv))
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ Refer ]

    // Deliberately no *_WithWrongPermission_ReturnsForbidden test here — Refer is
    // [Authorize] + [HasPermissionSkipValidate] with no [HasPermission] at all (see the
    // controller's own doc comment), so ANY authenticated user succeeds regardless of their
    // permission set. Proving a 403 here would be proving something the action intentionally
    // does not do.

    [Fact]
    public async Task Refer_AsAnyAuthenticatedUser_ReturnsOk()
    {
        // Arrange
        var mockReferResult = Fake.Of<CandidateModel>();
        _mediator.Setup(x => x.Send(It.IsAny<ReferCandidateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockReferResult);

        var response = await CreatePostRequest(DomainPath.Add(CandidateController.ReferPath), new ReferCandidateModel
        {
            FirstName = "Referred",
            LastName = "Candidate",
        })
            .WithPermission() // zero permissions — still succeeds, since Refer needs none.
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Refer_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(DomainPath.Add(CandidateController.ReferPath), new ReferCandidateModel
        {
            FirstName = "Referred",
            LastName = "Candidate",
        })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion
}
