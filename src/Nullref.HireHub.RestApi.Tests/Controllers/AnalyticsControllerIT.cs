using System.Net;
using Moq;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Queries;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// AnalyticsController: ten read-only reports (the original eight, plus offer-acceptance and
/// interviewer-load added in Chunk 27), every one gated by the same single
/// [HasPermission(ViewAnalytics)] (TIER0-CHUNK12-SPEC.md — see the controller's own doc comment
/// for why this couldn't be a class-level attribute). One happy-path/401/403 trio per action,
/// following PermissionControllerIT's proven shape. All query params are optional except
/// ApplicationDropOff's jobId, so no fixture data is needed for a 200 anywhere here — every
/// service method tolerates an empty (unseeded, beyond TenantSeedDataService's defaults)
/// tenant database and returns an empty/zeroed report rather than throwing.
/// </summary>
public class AnalyticsControllerIT : IntegrationTestBase
{
    public AnalyticsControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(AnalyticsController.ControllerMainPath);

    #region [ Funnel ]

    [Fact]
    public async Task Funnel_WithViewAnalyticsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.FunnelPath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Funnel_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.FunnelPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Funnel_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.FunnelPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ TimeInStage ]

    [Fact]
    public async Task TimeInStage_WithViewAnalyticsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.TimeInStagePath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task TimeInStage_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.TimeInStagePath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ TimeToFillHire ]

    [Fact]
    public async Task TimeToFillHire_WithViewAnalyticsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.TimeToFillHirePath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task TimeToFillHire_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.TimeToFillHirePath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ SourceEffectiveness ]

    [Fact]
    public async Task SourceEffectiveness_WithViewAnalyticsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.SourceEffectivenessPath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task SourceEffectiveness_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.SourceEffectivenessPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ HiresOverTime ]

    [Fact]
    public async Task HiresOverTime_WithViewAnalyticsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.HiresOverTimePath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task HiresOverTime_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.HiresOverTimePath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ PipelineCounts ]

    [Fact]
    public async Task PipelineCounts_WithViewAnalyticsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.PipelineCountsPath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task PipelineCounts_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.PipelineCountsPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ ApplicationDropOff ]

    [Fact]
    public async Task ApplicationDropOff_WithViewAnalyticsPermission_ReturnsOk()
    {
        // ApplicationDropOff is the one action here with a [Required] query param (jobId) - a
        // random, non-existent job id is fine: the report just comes back empty/zeroed, the same
        // as every other report against this unseeded-beyond-defaults tenant.
        var response = await CreateGetRequest($"{DomainPath.Add(AnalyticsController.ApplicationDropOffPath)}?jobId={Guid.NewGuid()}")
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task ApplicationDropOff_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath.Add(AnalyticsController.ApplicationDropOffPath)}?jobId={Guid.NewGuid()}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ TimeToFirstPosted ]

    [Fact]
    public async Task TimeToFirstPosted_WithViewAnalyticsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.TimeToFirstPostedPath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task TimeToFirstPosted_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.TimeToFirstPostedPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ OfferAcceptance ]

    [Fact]
    public async Task OfferAcceptance_WithViewAnalyticsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.OfferAcceptancePath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task OfferAcceptance_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.OfferAcceptancePath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task OfferAcceptance_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.OfferAcceptancePath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ InterviewerLoad ]

    [Fact]
    public async Task InterviewerLoad_WithViewAnalyticsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.InterviewerLoadPath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task InterviewerLoad_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.InterviewerLoadPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task InterviewerLoad_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath.Add(AnalyticsController.InterviewerLoadPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ StageFlow / StageDurations (Chunk 52f) ]

    private static string FlowUrl(Guid? jobId, string? from = null, string? to = null)
        => $"{DomainPath.Add(AnalyticsController.StageFlowPath)}?{(jobId == null ? "" : $"jobId={jobId}")}{(from == null ? "" : $"&from={from}")}{(to == null ? "" : $"&to={to}")}";

    private static string DurationsUrl(Guid jobId, Guid stageId, string? from = null, string? to = null)
        => $"{DomainPath.Add(AnalyticsController.StageDurationsPath)}?jobId={jobId}&stageId={stageId}{(from == null ? "" : $"&from={from}")}{(to == null ? "" : $"&to={to}")}";

    [Fact]
    public async Task StageFlow_WithViewAnalyticsPermission_ReturnsOk_AndSendsTheJobAndDates()
    {
        var sent = new List<GetStageFlowAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetStageFlowAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<StageFlowReportModel>, CancellationToken>((query, _) => sent.Add((GetStageFlowAnalyticsQuery)query))
            .ReturnsAsync(new StageFlowReportModel());
        var jobId = Guid.NewGuid();

        var response = await CreateGetRequest(FlowUrl(jobId, "2026-03-01", "2026-03-31"))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent);
        Assert.Equal(jobId, query.JobId);
        Assert.Equal(new DateOnly(2026, 3, 1), query.From);
        Assert.Equal(new DateOnly(2026, 3, 31), query.To);
    }

    [Fact]
    public async Task StageFlow_WithoutDates_DefaultsToTheTrailing90DaysEndingToday()
    {
        var sent = new List<GetStageFlowAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetStageFlowAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<StageFlowReportModel>, CancellationToken>((query, _) => sent.Add((GetStageFlowAnalyticsQuery)query))
            .ReturnsAsync(new StageFlowReportModel());

        await AssertOkResponse(await CreateGetRequest(FlowUrl(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client));

        var query = Assert.Single(sent);
        Assert.Equal(90, query.To.DayNumber - query.From.DayNumber + 1);
        Assert.InRange(query.To.DayNumber - DateOnly.FromDateTime(DateTime.UtcNow).DayNumber, -1, 1);
    }

    [Fact]
    public async Task StageFlow_ResponseIsCamelCaseWithStringEnumsAndIsoDates()
    {
        var jobId = Guid.NewGuid();
        var stageId = Guid.NewGuid();
        _mediator.Setup(x => x.Send(It.IsAny<GetStageFlowAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StageFlowReportModel
            {
                ReportType = ReportTypeConstants.Activity,
                JobId = jobId,
                From = new DateOnly(2026, 3, 1),
                To = new DateOnly(2026, 3, 2),
                TicketCount = 6,
                MinimumSampleSize = 5,
                Stages = [new StageFlowStageModel { StageId = stageId, StageName = "Screen", Ordinal = 1, Kind = StageKindConstants.Active }],
                Days = [new StageFlowDayModel { Date = new DateOnly(2026, 3, 1), Counts = [4] }],
            });

        var response = await CreateGetRequest(FlowUrl(jobId)).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);
        var json = await response.Content.ReadAsStringAsync();

        Assert.Contains("\"ticketCount\":6", json);
        Assert.Contains("\"kind\":\"Active\"", json);
        Assert.Contains("\"date\":\"2026-03-01\"", json);
        Assert.Contains("\"counts\":[4]", json);
        Assert.Contains("\"isSuppressed\":false", json);
    }

    [Fact]
    public async Task StageFlow_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(FlowUrl(Guid.NewGuid())).WithInvalidAuthorizationHeader().SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task StageFlow_WithoutViewAnalytics_ReturnsForbidden_AndNeverReachesTheService()
    {
        await AssertForbiddenResponse(await CreateGetRequest(FlowUrl(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));
        await AssertForbiddenResponse(await CreateGetRequest(FlowUrl(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetStageFlowAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task StageFlow_WithoutAJobId_ReturnsBadRequest()
    {
        var response = await CreateGetRequest(FlowUrl((Guid?)null)).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task StageFlow_RangeTooLong_Is422_AndAJobTheCallerCannotSeeIs404()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetStageFlowAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new RequestValidationException("to", "The date range can be at most 180 days."));

        var tooLong = await CreateGetRequest(FlowUrl(Guid.NewGuid(), "2026-01-01", "2026-12-31")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooLong.StatusCode);

        _mediator.Setup(x => x.Send(It.IsAny<GetStageFlowAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException("LoadAccessibleJob"));

        await AssertNotFoundResponse(await CreateGetRequest(FlowUrl(Guid.NewGuid())).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));
    }

    [Fact]
    public async Task StageDurations_WithViewAnalyticsPermission_ReturnsOk_AndSendsJobStageAndDates()
    {
        var sent = new List<GetStageDurationsAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetStageDurationsAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<StageDurationsReportModel>, CancellationToken>((query, _) => sent.Add((GetStageDurationsAnalyticsQuery)query))
            .ReturnsAsync(new StageDurationsReportModel());
        var jobId = Guid.NewGuid();
        var stageId = Guid.NewGuid();

        var response = await CreateGetRequest(DurationsUrl(jobId, stageId, "2026-03-01", "2026-03-31"))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent);
        Assert.Equal(jobId, query.JobId);
        Assert.Equal(stageId, query.StageId);
        Assert.Equal(new DateOnly(2026, 3, 1), query.From);
        Assert.Equal(new DateOnly(2026, 3, 31), query.To);
    }

    [Fact]
    public async Task StageDurations_ResponseHasTheTargetAndPointsButNoCandidateName()
    {
        var ticketId = Guid.NewGuid();
        _mediator.Setup(x => x.Send(It.IsAny<GetStageDurationsAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StageDurationsReportModel
            {
                ReportType = ReportTypeConstants.Activity,
                TargetDays = 3,
                StayCount = 5,
                AverageDays = 3.2,
                RollingWindow = 10,
                Points = [new StageDurationPointModel { TicketId = ticketId, ExitDate = new DateOnly(2026, 3, 4), DaysInStage = 3.5, RollingAverageDays = null }],
            });

        var response = await CreateGetRequest(DurationsUrl(Guid.NewGuid(), Guid.NewGuid())).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);
        var json = await response.Content.ReadAsStringAsync();

        Assert.Contains("\"targetDays\":3", json);
        Assert.Contains($"\"ticketId\":\"{ticketId}\"", json);
        Assert.Contains("\"exitDate\":\"2026-03-04\"", json);
        Assert.DoesNotContain("candidate", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task StageDurations_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DurationsUrl(Guid.NewGuid(), Guid.NewGuid())).WithInvalidAuthorizationHeader().SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task StageDurations_WithoutViewAnalytics_ReturnsForbidden_AndNeverReachesTheService()
    {
        await AssertForbiddenResponse(await CreateGetRequest(DurationsUrl(Guid.NewGuid(), Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetStageDurationsAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task StageDurations_UnknownStage_Is404()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetStageDurationsAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException("GetStageDurations"));

        await AssertNotFoundResponse(await CreateGetRequest(DurationsUrl(Guid.NewGuid(), Guid.NewGuid())).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));
    }

    #endregion

    #region [ SourceYield (Chunk 55c) ]

    private static string YieldUrl(string? from = null, string? to = null, string? specialty = null)
        => $"{DomainPath.Add(AnalyticsController.SourceYieldPath)}?x=1{(from == null ? "" : $"&from={from}")}{(to == null ? "" : $"&to={to}")}{(specialty == null ? "" : $"&specialty={Uri.EscapeDataString(specialty)}")}";

    [Fact]
    public async Task SourceYield_WithViewAnalyticsPermission_ReturnsOk_AndSendsTheDatesAndSpecialty()
    {
        var sent = new List<GetSourceYieldAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetSourceYieldAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<SourceYieldReportModel>, CancellationToken>((query, _) => sent.Add((GetSourceYieldAnalyticsQuery)query))
            .ReturnsAsync(new SourceYieldReportModel());

        var response = await CreateGetRequest(YieldUrl("2026-03-01", "2026-03-31", "Med/Surg"))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent);
        Assert.Equal(new DateOnly(2026, 3, 1), query.From);
        Assert.Equal(new DateOnly(2026, 3, 31), query.To);
        Assert.Equal("Med/Surg", query.Specialty);
    }

    [Fact]
    public async Task SourceYield_WithoutDates_DefaultsToTheTrailing90DaysEndingToday_AndNoSpecialty()
    {
        var sent = new List<GetSourceYieldAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetSourceYieldAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<SourceYieldReportModel>, CancellationToken>((query, _) => sent.Add((GetSourceYieldAnalyticsQuery)query))
            .ReturnsAsync(new SourceYieldReportModel());

        await AssertOkResponse(await CreateGetRequest(YieldUrl())
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client));

        var query = Assert.Single(sent);
        Assert.Equal(90, query.To.DayNumber - query.From.DayNumber + 1);
        Assert.InRange(query.To.DayNumber - DateOnly.FromDateTime(DateTime.UtcNow).DayNumber, -1, 1);
        Assert.Empty(query.Specialty);
    }

    [Fact]
    public async Task SourceYield_ResponseIsCamelCaseWithStringEnumsAndIsoDates()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetSourceYieldAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SourceYieldReportModel
            {
                ReportType = ReportTypeConstants.Cohort,
                From = new DateOnly(2026, 3, 1),
                To = new DateOnly(2026, 3, 2),
                TicketCount = 9,
                ChartedTicketCount = 6,
                MinimumSampleSize = 5,
                Stages = [new SourceYieldStageModel { Stage = SourceYieldStageConstants.Placed, Name = "Placed", Description = "d" }],
                Sources = [new SourceYieldSourceModel { Name = "Board", IsIntegrationClient = true, TicketCount = 6, StageCounts = [2], PlacedCount = 2, PlacementRate = 0.33m }],
            });

        var response = await CreateGetRequest(YieldUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);
        var json = await response.Content.ReadAsStringAsync();

        Assert.Contains("\"chartedTicketCount\":6", json);
        Assert.Contains("\"stage\":\"Placed\"", json);
        Assert.Contains("\"from\":\"2026-03-01\"", json);
        Assert.Contains("\"isIntegrationClient\":true", json);
        Assert.Contains("\"stageCounts\":[2]", json);
        Assert.Contains("\"isSuppressed\":false", json);
    }

    [Fact]
    public async Task SourceYield_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(YieldUrl()).WithInvalidAuthorizationHeader().SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task SourceYield_WithoutViewAnalytics_ReturnsForbidden_AndNeverReachesTheService()
    {
        await AssertForbiddenResponse(await CreateGetRequest(YieldUrl())
            .WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));
        await AssertForbiddenResponse(await CreateGetRequest(YieldUrl())
            .WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetSourceYieldAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region [ RecruiterConversion (Chunk 55b) ]

    private static string ConversionUrl(string? from = null, string? to = null)
        => $"{DomainPath.Add(AnalyticsController.RecruiterConversionPath)}?x=1{(from == null ? "" : $"&from={from}")}{(to == null ? "" : $"&to={to}")}";

    [Fact]
    public async Task RecruiterConversion_WithViewAnalyticsPermission_ReturnsOk_AndSendsTheDates()
    {
        var sent = new List<GetRecruiterConversionAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetRecruiterConversionAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<RecruiterConversionReportModel>, CancellationToken>((query, _) => sent.Add((GetRecruiterConversionAnalyticsQuery)query))
            .ReturnsAsync(new RecruiterConversionReportModel());

        var response = await CreateGetRequest(ConversionUrl("2026-03-01", "2026-03-31"))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent);
        Assert.Equal(new DateOnly(2026, 3, 1), query.From);
        Assert.Equal(new DateOnly(2026, 3, 31), query.To);
    }

    [Fact]
    public async Task RecruiterConversion_WithoutDates_DefaultsToTheTrailing90DaysEndingToday()
    {
        var sent = new List<GetRecruiterConversionAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetRecruiterConversionAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<RecruiterConversionReportModel>, CancellationToken>((query, _) => sent.Add((GetRecruiterConversionAnalyticsQuery)query))
            .ReturnsAsync(new RecruiterConversionReportModel());

        await AssertOkResponse(await CreateGetRequest(ConversionUrl())
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client));

        var query = Assert.Single(sent);
        Assert.Equal(90, query.To.DayNumber - query.From.DayNumber + 1);
        Assert.InRange(query.To.DayNumber - DateOnly.FromDateTime(DateTime.UtcNow).DayNumber, -1, 1);
    }

    [Fact]
    public async Task RecruiterConversion_ResponseIsCamelCaseWithStringEnumsAndIsoDates()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetRecruiterConversionAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecruiterConversionReportModel
            {
                ReportType = ReportTypeConstants.Activity,
                From = new DateOnly(2026, 3, 1),
                To = new DateOnly(2026, 3, 2),
                MinimumSampleSize = 5,
                Steps = [new RecruiterConversionStepModel { Step = DeskMetricConstants.Starts, Name = "Starts", Description = "d" }],
                TeamStepCounts = [9, 4, 2, 1],
                TeamSubmitToInterviewRatio = 0.444m,
                Recruiters = [new RecruiterConversionRowModel { Name = "Rita Recruiter", SubmittalCount = 9, StepCounts = [9, 4, 2, 1], PlacementCount = 1, SubmitToInterviewRatio = 0.444m }],
            });

        var response = await CreateGetRequest(ConversionUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);
        var json = await response.Content.ReadAsStringAsync();

        Assert.Contains("\"step\":\"Starts\"", json);
        Assert.Contains("\"from\":\"2026-03-01\"", json);
        Assert.Contains("\"submittalCount\":9", json);
        Assert.Contains("\"stepCounts\":[9,4,2,1]", json);
        Assert.Contains("\"isSuppressed\":false", json);
        Assert.Contains("\"isUnassigned\":false", json);
    }

    [Fact]
    public async Task RecruiterConversion_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(ConversionUrl()).WithInvalidAuthorizationHeader().SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task RecruiterConversion_WithoutViewAnalytics_ReturnsForbidden_AndNeverReachesTheService()
    {
        await AssertForbiddenResponse(await CreateGetRequest(ConversionUrl())
            .WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));
        await AssertForbiddenResponse(await CreateGetRequest(ConversionUrl())
            .WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetRecruiterConversionAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region [ Spread (Chunk 62a) ]

    private static string SpreadUrl(string? from = null, string? to = null, string? groupBy = null)
        => $"{DomainPath.Add(AnalyticsController.SpreadPath)}?x=1{(from == null ? "" : $"&from={from}")}{(to == null ? "" : $"&to={to}")}{(groupBy == null ? "" : $"&groupBy={groupBy}")}";

    [Fact]
    public async Task Spread_WithBothViewAnalyticsAndViewRates_ReturnsOk_AndSendsTheRangeAndGrouping()
    {
        var sent = new List<GetSpreadAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetSpreadAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<SpreadReportModel>, CancellationToken>((query, _) => sent.Add((GetSpreadAnalyticsQuery)query))
            .ReturnsAsync(new SpreadReportModel { GroupBy = "facility", Rows = [new SpreadRowModel { Key = "k", Name = "Mercy North", AssignmentCount = 6, Spread = 4200.5m, BandCounts = [1, 2, 3] }] });

        var response = await CreateGetRequest(SpreadUrl("2026-03-01", "2026-03-31", "facility"))
            .WithPermission(PermissionConstants.ViewAnalytics, PermissionConstants.ViewRates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent);
        Assert.Equal((new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), "facility"), (query.From, query.To, query.GroupBy));
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"spread\":4200.5", json);
        Assert.Contains("\"bandCounts\":[1,2,3]", json);
    }

    [Fact]
    public async Task Spread_NeedsBothPermissions_ViewAnalyticsAloneAndViewRatesAloneAreForbidden()
    {
        await AssertForbiddenResponse(await CreateGetRequest(SpreadUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));
        await AssertForbiddenResponse(await CreateGetRequest(SpreadUrl()).WithPermission(PermissionConstants.ViewRates).SendAsync(_client));
        await AssertForbiddenResponse(await CreateGetRequest(SpreadUrl()).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetSpreadAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Spread_Unauthenticated_ReturnsUnauthorized()
    {
        await AssertUnauthorizedResponse(await CreateGetRequest(SpreadUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));
    }

    #endregion

    #region [ TimeToFillChart (Chunk 63c) ]

    private static string TimeToFillChartUrl(string? from = null, string? to = null)
        => $"{DomainPath.Add(AnalyticsController.TimeToFillChartPath)}?x=1{(from == null ? "" : $"&from={from}")}{(to == null ? "" : $"&to={to}")}";

    [Fact]
    public async Task TimeToFillChart_WithViewAnalytics_ReturnsOk_AndSendsTheRange()
    {
        var sent = new List<GetTimeToFillChartAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetTimeToFillChartAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<TimeToFillChartReportModel>, CancellationToken>((query, _) => sent.Add((GetTimeToFillChartAnalyticsQuery)query))
            .ReturnsAsync(new TimeToFillChartReportModel
            {
                HireCount = 5, MinimumSampleSize = 5, RollingWindow = 10, AverageDays = 30,
                Points = [new TimeToFillChartPointModel { TicketId = Guid.NewGuid(), HireDate = new DateOnly(2026, 3, 9), Days = 30, Basis = "Applied" }],
            });

        var response = await CreateGetRequest(TimeToFillChartUrl("2026-03-01", "2026-03-31"))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent);
        Assert.Equal((new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)), (query.From, query.To));
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"basis\":\"Applied\"", json);
        Assert.Contains("\"averageDays\":30", json);
    }

    [Fact]
    public async Task TimeToFillChart_WithoutViewAnalytics_IsForbidden_AndUnauthenticatedIsUnauthorized()
    {
        await AssertForbiddenResponse(await CreateGetRequest(TimeToFillChartUrl()).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(TimeToFillChartUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetTimeToFillChartAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region [ Owner's forward view (Chunk 64a) ]

    private static string BookedGpUrl(string? weeks = null) => $"{DomainPath.Add(AnalyticsController.BookedGpPath)}?x=1{(weeks == null ? "" : $"&weeks={weeks}")}";

    private static string HeadsOnBillingUrl(string? from = null, string? to = null)
        => $"{DomainPath.Add(AnalyticsController.HeadsOnBillingPath)}?x=1{(from == null ? "" : $"&from={from}")}{(to == null ? "" : $"&to={to}")}";

    [Fact]
    public async Task BookedGp_WithViewAnalytics_ReturnsOk_AndSendsTheWeeks_ThirteenByDefault()
    {
        var sent = new List<GetBookedGpAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetBookedGpAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<BookedGpReportModel>, CancellationToken>((query, _) => sent.Add((GetBookedGpAnalyticsQuery)query))
            .ReturnsAsync(new BookedGpReportModel { WeekCount = 13, AssignmentCount = 6, TotalContracted = 41230.5m, Weeks = [new BookedGpWeekModel { WeekStart = new DateOnly(2026, 3, 2), WeekEnd = new DateOnly(2026, 3, 8), Contracted = 3600m }] });

        var response = await CreateGetRequest(BookedGpUrl("26")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);
        await AssertOkResponse(response);
        await AssertOkResponse(await CreateGetRequest(BookedGpUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        Assert.Equal([26, 13], sent.Select(x => x.Weeks));
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"totalContracted\":41230.5", json);
        Assert.Contains("\"weekStart\":\"2026-03-02\"", json);
    }

    [Fact]
    public async Task BookedGp_WithoutViewRates_IsStillOk_AndTheMoneyIsNull()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetBookedGpAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookedGpReportModel { WeekCount = 13, RatesHidden = true, AssignmentCount = 6, Weeks = [new BookedGpWeekModel { ContractedCount = 6 }] });

        var response = await CreateGetRequest(BookedGpUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);

        await AssertOkResponse(response);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"ratesHidden\":true", json);
        Assert.Contains("\"totalContracted\":null", json);
        Assert.Contains("\"contractedCount\":6", json);
    }

    [Fact]
    public async Task BookedGp_WeeksOutsideTheRange_Is422()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetBookedGpAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new RequestValidationException("weeks", "weeks must be between 1 and 26."));

        var response = await CreateGetRequest(BookedGpUrl("0")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task BookedGp_WithoutViewAnalytics_IsForbidden_AndUnauthenticatedIsUnauthorized()
    {
        await AssertForbiddenResponse(await CreateGetRequest(BookedGpUrl()).WithPermission(PermissionConstants.ViewRates).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(BookedGpUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetBookedGpAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HeadsOnBilling_WithViewAnalytics_ReturnsOk_AndSendsTheRangeWidenedToWholeWeeks()
    {
        var sent = new List<GetHeadsOnBillingAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetHeadsOnBillingAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<HeadsOnBillingReportModel>, CancellationToken>((query, _) => sent.Add((GetHeadsOnBillingAnalyticsQuery)query))
            .ReturnsAsync(new HeadsOnBillingReportModel { CandidateCount = 9, Weeks = [new HeadsOnBillingWeekModel { WeekStart = new DateOnly(2026, 3, 2), Heads = 6, IsCurrent = true }] });

        // Wednesday 2026-03-04 to Thursday 2026-03-12: the Monday of the first week to the Sunday of the last.
        var response = await CreateGetRequest(HeadsOnBillingUrl("2026-03-04", "2026-03-12")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);
        await AssertOkResponse(await CreateGetRequest(HeadsOnBillingUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        Assert.Equal((new DateOnly(2026, 3, 2), new DateOnly(2026, 3, 15)), (sent[0].From, sent[0].To));
        Assert.Equal(DayOfWeek.Monday, sent[1].From.DayOfWeek);
        Assert.Equal(DayOfWeek.Sunday, sent[1].To.DayOfWeek);
        Assert.Equal(39 * 7, sent[1].To.DayNumber - sent[1].From.DayNumber + 1);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"heads\":6", json);
        Assert.Contains("\"isCurrent\":true", json);
    }

    [Fact]
    public async Task HeadsOnBilling_FromAfterTo_AndARangeOverTheMaximum_Are422_BeforeTheService()
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CreateGetRequest(HeadsOnBillingUrl("2026-03-20", "2026-03-01")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CreateGetRequest(HeadsOnBillingUrl("2025-01-01", "2026-03-01")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client)).StatusCode);

        _mediator.Verify(x => x.Send(It.IsAny<GetHeadsOnBillingAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HeadsOnBilling_WithoutViewAnalytics_IsForbidden_AndUnauthenticatedIsUnauthorized()
    {
        await AssertForbiddenResponse(await CreateGetRequest(HeadsOnBillingUrl()).WithPermission(PermissionConstants.ViewRates).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(HeadsOnBillingUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetHeadsOnBillingAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region [ Client scorecards (Chunk 65a) ]

    private static string ClientScorecardsUrl(string? from = null, string? to = null)
        => $"{DomainPath.Add(AnalyticsController.ClientScorecardsPath)}?x=1{(from == null ? "" : $"&from={from}")}{(to == null ? "" : $"&to={to}")}";

    [Fact]
    public async Task ClientScorecards_WithViewAnalytics_ReturnsOk_SendsTheRange_AndSerialisesTheFigures()
    {
        var sent = new List<GetClientScorecardsAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetClientScorecardsAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<ClientScorecardListModel>, CancellationToken>((query, _) => sent.Add((GetClientScorecardsAnalyticsQuery)query))
            .ReturnsAsync(new ClientScorecardListModel
            {
                MinimumSampleSize = 5, CanViewRates = true,
                Agency = new ClientScorecardModel { Name = "Agency" },
                Clients = [new ClientScorecardModel { Name = "Cedar Grove", Figures = [new ClientScorecardFigureModel { Figure = ClientScorecardFigureConstants.ResponseDays, Name = "Client response time", Value = 1.4m, SampleSize = 12, AgencyValue = 2.1m, AgencySampleSize = 40 }] }],
            });

        var response = await CreateGetRequest(ClientScorecardsUrl("2026-03-01", "2026-03-31"))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent);
        Assert.Equal((new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)), (query.From, query.To));
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"figure\":\"ResponseDays\"", json);
        Assert.Contains("\"agencyValue\":2.1", json);
        Assert.Contains("\"canViewRates\":true", json);
    }

    [Fact]
    public async Task ClientScorecards_WithoutDates_DefaultsToTheTrailing90DaysEndingToday()
    {
        var sent = new List<GetClientScorecardsAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetClientScorecardsAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<ClientScorecardListModel>, CancellationToken>((query, _) => sent.Add((GetClientScorecardsAnalyticsQuery)query))
            .ReturnsAsync(new ClientScorecardListModel());

        await AssertOkResponse(await CreateGetRequest(ClientScorecardsUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        var query = Assert.Single(sent);
        Assert.Equal(90, query.To.DayNumber - query.From.DayNumber + 1);
        Assert.InRange(query.To.DayNumber - DateOnly.FromDateTime(DateTime.UtcNow).DayNumber, -1, 1);
    }

    [Fact]
    public async Task ClientScorecards_WithoutViewAnalytics_IsForbidden_AndUnauthenticatedIsUnauthorized()
    {
        await AssertForbiddenResponse(await CreateGetRequest(ClientScorecardsUrl()).WithPermission(PermissionConstants.ViewRates).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(ClientScorecardsUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetClientScorecardsAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region [ GP concentration (Chunk 65b) ]

    private static string GpConcentrationUrl(string? from = null, string? to = null)
        => $"{DomainPath.Add(AnalyticsController.GpConcentrationPath)}?x=1{(from == null ? "" : $"&from={from}")}{(to == null ? "" : $"&to={to}")}";

    [Fact]
    public async Task GpConcentration_WithBothViewAnalyticsAndViewRates_ReturnsOk_SendsTheRange_AndSerialisesTheBlocks()
    {
        var sent = new List<GetGpConcentrationAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetGpConcentrationAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<GpConcentrationReportModel>, CancellationToken>((query, _) => sent.Add((GetGpConcentrationAnalyticsQuery)query))
            .ReturnsAsync(new GpConcentrationReportModel
            {
                MinimumSampleSize = 5, AssignmentCount = 9, TotalGp = 5000.5m, TopClientShare = 0.41m, TopClientName = "Cedar Grove",
                Clients = [new GpConcentrationClientModel { Key = "k", Name = "Cedar Grove", AssignmentCount = 9, Gp = 5000.5m, Share = 1m, Facilities = [new GpConcentrationFacilityModel { Key = "f", Name = "Riverside", AssignmentCount = 9, Gp = 5000.5m, ShareOfClient = 1m }] }],
            });

        var response = await CreateGetRequest(GpConcentrationUrl("2026-03-01", "2026-03-31"))
            .WithPermission(PermissionConstants.ViewAnalytics, PermissionConstants.ViewRates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent);
        Assert.Equal((new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)), (query.From, query.To));
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"totalGp\":5000.5", json);
        Assert.Contains("\"topClientShare\":0.41", json);
        Assert.Contains("\"shareOfClient\":1", json);
    }

    [Fact]
    public async Task GpConcentration_WithoutDates_DefaultsToTheTrailing90DaysEndingToday()
    {
        var sent = new List<GetGpConcentrationAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetGpConcentrationAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<GpConcentrationReportModel>, CancellationToken>((query, _) => sent.Add((GetGpConcentrationAnalyticsQuery)query))
            .ReturnsAsync(new GpConcentrationReportModel());

        await AssertOkResponse(await CreateGetRequest(GpConcentrationUrl()).WithPermission(PermissionConstants.ViewAnalytics, PermissionConstants.ViewRates).SendAsync(_client));

        var query = Assert.Single(sent);
        Assert.Equal(90, query.To.DayNumber - query.From.DayNumber + 1);
    }

    [Fact]
    public async Task GpConcentration_NeedsBothPermissions_AndUnauthenticatedIsUnauthorized()
    {
        await AssertForbiddenResponse(await CreateGetRequest(GpConcentrationUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));
        await AssertForbiddenResponse(await CreateGetRequest(GpConcentrationUrl()).WithPermission(PermissionConstants.ViewRates).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(GpConcentrationUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetGpConcentrationAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region [ CrossTab (Chunk 63a) ]

    private static string CrossTabUrl(string? from = null, string? to = null, string? groupBy = null)
        => $"{DomainPath.Add(AnalyticsController.CrossTabPath)}?x=1{(from == null ? "" : $"&from={from}")}{(to == null ? "" : $"&to={to}")}{(groupBy == null ? "" : $"&groupBy={Uri.EscapeDataString(groupBy)}")}";

    [Fact]
    public async Task CrossTab_WithViewAnalytics_ReturnsOk_AndSendsTheRangeAndGrouping()
    {
        var sent = new List<GetCrossTabAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetCrossTabAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<CrossTabReportModel>, CancellationToken>((query, _) => sent.Add((GetCrossTabAnalyticsQuery)query))
            .ReturnsAsync(new CrossTabReportModel
            {
                RowDimension = "recruiter", ColumnDimension = "stage", TicketCount = 12,
                Rows = [new CrossTabHeaderModel { Key = "k", Name = "Ann", Total = 12 }], Columns = [new CrossTabHeaderModel { Key = "applied", Name = "Applied", Total = 12 }],
                Cells = [new CrossTabCellModel { RowKey = "k", ColumnKey = "applied", Count = 12 }],
            });

        var response = await CreateGetRequest(CrossTabUrl("2026-03-01", "2026-03-31", "recruiter,stage"))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent);
        Assert.Equal((new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), "recruiter,stage"), (query.From, query.To, query.GroupBy));
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"rowDimension\":\"recruiter\"", json);
        Assert.Contains("\"count\":12", json);
    }

    [Fact]
    public async Task CrossTab_WithoutViewAnalytics_IsForbidden_AndUnauthenticatedIsUnauthorized()
    {
        await AssertForbiddenResponse(await CreateGetRequest(CrossTabUrl()).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(CrossTabUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetCrossTabAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region [ Demand and OpeningsFlow (Chunk 55d) ]

    private static string DemandUrl(string? groupBy = null)
        => $"{DomainPath.Add(AnalyticsController.DemandPath)}?x=1{(groupBy == null ? "" : $"&groupBy={Uri.EscapeDataString(groupBy)}")}";

    private static string FlowUrl(string? from = null, string? to = null)
        => $"{DomainPath.Add(AnalyticsController.OpeningsFlowPath)}?x=1{(from == null ? "" : $"&from={from}")}{(to == null ? "" : $"&to={to}")}";

    [Fact]
    public async Task Demand_WithViewAnalyticsPermission_ReturnsOk_AndSendsTheGrouping()
    {
        var sent = new List<GetDemandAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetDemandAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<DemandReportModel>, CancellationToken>((query, _) => sent.Add((GetDemandAnalyticsQuery)query))
            .ReturnsAsync(new DemandReportModel());

        await AssertOkResponse(await CreateGetRequest(DemandUrl("specialty,state"))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client));

        Assert.Equal("specialty,state", Assert.Single(sent).GroupBy);
    }

    [Fact]
    public async Task Demand_ResponseIsCamelCaseWithStringEnums()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetDemandAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DemandReportModel
            {
                ReportType = ReportTypeConstants.Snapshot,
                GroupBy = "specialty,state",
                OpenOpeningCount = 3,
                OpenJobCount = 2,
                Rows = [new DemandRowModel { Key = "ICU", Name = "ICU", OpenOpenings = 3, JobCount = 2 }],
                Columns = [new DemandColumnModel { Key = "unknown", Name = "Unknown state", IsUnknown = true, OpenOpenings = 3, JobCount = 2 }],
                Cells = [new DemandCellModel { RowKey = "ICU", ColumnKey = "unknown", OpenOpenings = 3, JobCount = 2 }],
            });

        var response = await CreateGetRequest(DemandUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);
        var json = await response.Content.ReadAsStringAsync();

        Assert.Contains("\"reportType\":\"Snapshot\"", json);
        Assert.Contains("\"openOpeningCount\":3", json);
        Assert.Contains("\"isUnknown\":true", json);
        Assert.Contains("\"rowKey\":\"ICU\"", json);
    }

    [Fact]
    public async Task Demand_Unauthenticated_ReturnsUnauthorized()
        => await AssertUnauthorizedResponse(await CreateGetRequest(DemandUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));

    [Fact]
    public async Task Demand_WithoutViewAnalytics_ReturnsForbidden_AndNeverReachesTheService()
    {
        await AssertForbiddenResponse(await CreateGetRequest(DemandUrl()).WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetDemandAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region [ FallOffs (Chunk 67a) ]

    private static string FallOffsUrl(string? query = null)
        => $"{DomainPath.Add(AnalyticsController.FallOffsPath)}?x=1{query}";

    [Fact]
    public async Task FallOffs_WithViewAnalyticsPermission_ReturnsOk_AndSendsTheRangeAndGrouping()
    {
        var sent = new List<GetFallOffsPlacementOutcomesQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetFallOffsPlacementOutcomesQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<FallOffReportModel>, CancellationToken>((query, _) => sent.Add((GetFallOffsPlacementOutcomesQuery)query))
            .ReturnsAsync(new FallOffReportModel());

        await AssertOkResponse(await CreateGetRequest(FallOffsUrl("&from=2026-01-01&to=2026-06-30&groupBy=client")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        var query = Assert.Single(sent);
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30), "client"), (query.From, query.To, query.GroupBy));
    }

    [Fact]
    public async Task FallOffs_WithoutDatesOrGrouping_SendsTheTrailingTwelveWholeMonths_AndAnEmptyGroupBy()
    {
        var sent = new List<GetFallOffsPlacementOutcomesQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetFallOffsPlacementOutcomesQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<FallOffReportModel>, CancellationToken>((query, _) => sent.Add((GetFallOffsPlacementOutcomesQuery)query))
            .ReturnsAsync(new FallOffReportModel());

        await AssertOkResponse(await CreateGetRequest(FallOffsUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        var query = Assert.Single(sent);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Assert.Equal(1, query.From.Day);
        Assert.InRange((today.DayNumber - query.From.DayNumber), 330, 366);
        Assert.InRange(query.To.DayNumber - today.DayNumber, -1, 1);
        Assert.Equal(string.Empty, query.GroupBy);
    }

    [Fact]
    public async Task FallOffs_ResponseIsCamelCase_AndANullWhereTheCountIsWithheld()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetFallOffsPlacementOutcomesQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FallOffReportModel
            {
                GroupBy = "recruiter", MinimumSampleSize = 5, DueToStart = 140, FallOffs = 12, BeforeStart = 7, AfterStart = 5, Rate = 0.086m, Summary = "12 of 140",
                Months = [new FallOffMonthModel { MonthStart = new DateOnly(2026, 9, 1), DueToStart = 3, IsSuppressed = true }],
                ByParty = [new FallOffPartyRowModel { CancelledBy = AssignmentCancelledByConstants.Facility, Label = "Facility", ReasonName = "Census low", BeforeStart = 1, AfterStart = 2 }],
                Groups = [new FallOffGroupRowModel { Key = null, Label = "Unassigned", DueToStart = 2, IsSuppressed = true }],
            });

        var json = await (await CreateGetRequest(FallOffsUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client)).Content.ReadAsStringAsync();

        Assert.Contains("\"dueToStart\":140", json);
        Assert.Contains("\"fallOffs\":12", json);
        Assert.Contains("\"rate\":0.086", json);
        Assert.Contains("\"monthStart\":\"2026-09-01\"", json);
        Assert.Contains("\"cancelledBy\":\"Facility\"", json);
        Assert.Contains("\"reasonName\":\"Census low\"", json);
        Assert.Contains("\"label\":\"Unassigned\"", json);
    }

    [Fact]
    public async Task FallOffs_Unauthenticated_ReturnsUnauthorized()
        => await AssertUnauthorizedResponse(await CreateGetRequest(FallOffsUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));

    [Fact]
    public async Task FallOffs_WithoutViewAnalytics_ReturnsForbidden_AndNeverReachesTheService()
    {
        await AssertForbiddenResponse(await CreateGetRequest(FallOffsUrl()).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetFallOffsPlacementOutcomesQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region [ Evaluations (Chunk 67b) ]

    private static string EvaluationsUrl(string? query = null)
        => $"{DomainPath.Add(AnalyticsController.EvaluationsPath)}?x=1{query}";

    [Fact]
    public async Task Evaluations_WithViewAnalyticsPermission_ReturnsOk_AndSendsTheRange()
    {
        var sent = new List<GetEvaluationsPlacementOutcomesQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetEvaluationsPlacementOutcomesQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<EvaluationReportModel>, CancellationToken>((query, _) => sent.Add((GetEvaluationsPlacementOutcomesQuery)query))
            .ReturnsAsync(new EvaluationReportModel());

        await AssertOkResponse(await CreateGetRequest(EvaluationsUrl("&from=2026-01-01&to=2026-06-30")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        var query = Assert.Single(sent);
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30)), (query.From, query.To));
    }

    [Fact]
    public async Task Evaluations_WithoutDates_SendsTheTrailingTwelveWholeMonths()
    {
        var sent = new List<GetEvaluationsPlacementOutcomesQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetEvaluationsPlacementOutcomesQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<EvaluationReportModel>, CancellationToken>((query, _) => sent.Add((GetEvaluationsPlacementOutcomesQuery)query))
            .ReturnsAsync(new EvaluationReportModel());

        await AssertOkResponse(await CreateGetRequest(EvaluationsUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        var query = Assert.Single(sent);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Assert.Equal(1, query.From.Day);
        Assert.InRange(today.DayNumber - query.From.DayNumber, 330, 366);
        Assert.InRange(query.To.DayNumber - today.DayNumber, -1, 1);
    }

    [Fact]
    public async Task Evaluations_ResponseIsCamelCase_AndANullWhereTheRowIsWithheld()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetEvaluationsPlacementOutcomesQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EvaluationReportModel
            {
                MinimumSampleSize = 5, Summary = "38 ratings",
                Facilities = [new FacilityRatingRowModel { FacilityName = "Oak Valley", RatedCount = 12, AverageRating = 4.6m, WouldRehireRate = 0.9m, DoNotReturnCount = 1 }, new FacilityRatingRowModel { FacilityName = "Unknown facility", RatedCount = 2, IsSuppressed = true }],
                Recruiters = [new DnrRateRowModel { Name = "Unassigned", Placements = 3, IsSuppressed = true }],
            });

        var json = await (await CreateGetRequest(EvaluationsUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client)).Content.ReadAsStringAsync();

        Assert.Contains("\"minimumSampleSize\":5", json);
        Assert.Contains("\"facilityName\":\"Oak Valley\"", json);
        Assert.Contains("\"averageRating\":4.6", json);
        Assert.Contains("\"wouldRehireRate\":0.9", json);
        Assert.Contains("\"averageRating\":null", json);
        Assert.Contains("\"doNotReturns\":null", json);
        Assert.Contains("\"placements\":3", json);
    }

    [Fact]
    public async Task Evaluations_Unauthenticated_ReturnsUnauthorized()
        => await AssertUnauthorizedResponse(await CreateGetRequest(EvaluationsUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));

    [Fact]
    public async Task Evaluations_WithoutViewAnalytics_ReturnsForbidden_AndNeverReachesTheService()
    {
        await AssertForbiddenResponse(await CreateGetRequest(EvaluationsUrl()).WithPermission(PermissionConstants.EditCandidates).SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetEvaluationsPlacementOutcomesQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region [ Retention and clinician lifetime (Chunk 67c) ]

    private static string RetentionUrl(string? query = null)
        => $"{DomainPath.Add(AnalyticsController.RetentionCohortsPath)}?x=1{query}";

    private static string ClinicianLtvUrl(string? query = null)
        => $"{DomainPath.Add(AnalyticsController.ClinicianLtvPath)}?x=1{query}";

    private static string PlacementMapUrl(string? query = null)
        => $"{DomainPath.Add(AnalyticsController.PlacementMapPath)}?x=1{query}";

    [Fact]
    public async Task RetentionCohorts_WithViewAnalyticsPermission_ReturnsOk_AndSendsTheMonthsAndTheRange()
    {
        var sent = new List<GetRetentionCohortsPlacementOutcomesQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetRetentionCohortsPlacementOutcomesQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<RetentionCohortReportModel>, CancellationToken>((query, _) => sent.Add((GetRetentionCohortsPlacementOutcomesQuery)query))
            .ReturnsAsync(new RetentionCohortReportModel());

        await AssertOkResponse(await CreateGetRequest(RetentionUrl("&months=6&from=2026-01-01&to=2026-06-30")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        var query = Assert.Single(sent);
        Assert.Equal((6, new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30)), (query.Months, query.From, query.To));
    }

    [Fact]
    public async Task RetentionCohorts_WithoutParameters_SendsTwelveMonthsAndTheTrailingTwelveWholeMonths()
    {
        var sent = new List<GetRetentionCohortsPlacementOutcomesQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetRetentionCohortsPlacementOutcomesQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<RetentionCohortReportModel>, CancellationToken>((query, _) => sent.Add((GetRetentionCohortsPlacementOutcomesQuery)query))
            .ReturnsAsync(new RetentionCohortReportModel());

        await AssertOkResponse(await CreateGetRequest(RetentionUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        var query = Assert.Single(sent);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Assert.Equal(12, query.Months);
        Assert.Equal(1, query.From.Day);
        Assert.InRange(today.DayNumber - query.From.DayNumber, 330, 366);
    }

    [Fact]
    public async Task RetentionCohorts_ResponseIsCamelCase_AndANullWhereTheCohortIsWithheld()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetRetentionCohortsPlacementOutcomesQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RetentionCohortReportModel
            {
                Months = 12, WindowDays = 30, Summary = "Of clinicians",
                Cohorts = [new RetentionCohortModel { CohortMonth = new DateOnly(2026, 5, 1), Size = 8, Cells = [new RetentionCellModel { Offset = 0, Retained = 8, Rate = 1m, IsPartial = true }] }, new RetentionCohortModel { CohortMonth = new DateOnly(2026, 6, 1), IsSuppressed = true }],
                Redeploy = new RedeployRateRowModel { Ended = 3, IsSuppressed = true },
                RedeployByRecruiter = [new RedeployRateGroupRowModel { Label = "Unassigned", Ended = 3, IsSuppressed = true }],
            });

        var json = await (await CreateGetRequest(RetentionUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client)).Content.ReadAsStringAsync();

        Assert.Contains("\"windowDays\":30", json);
        Assert.Contains("\"cohortMonth\":\"2026-05-01\"", json);
        Assert.Contains("\"size\":8", json);
        Assert.Contains("\"size\":null", json);
        Assert.Contains("\"isPartial\":true", json);
        Assert.Contains("\"redeployed\":null", json);
        Assert.Contains("\"redeployByRecruiter\":[{\"key\":null,\"label\":\"Unassigned\"", json);
    }

    [Fact]
    public async Task RetentionCohorts_Unauthenticated_ReturnsUnauthorized()
        => await AssertUnauthorizedResponse(await CreateGetRequest(RetentionUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));

    [Fact]
    public async Task RetentionCohorts_WithoutViewAnalytics_ReturnsForbidden_AndNeverReachesTheService()
    {
        await AssertForbiddenResponse(await CreateGetRequest(RetentionUrl()).WithPermission(PermissionConstants.EditCandidates).SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetRetentionCohortsPlacementOutcomesQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ClinicianLtv_WithViewAnalyticsPermission_ReturnsOk_AndSendsTopOrTwenty()
    {
        var sent = new List<GetClinicianLtvPlacementOutcomesQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetClinicianLtvPlacementOutcomesQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<ClinicianLtvReportModel>, CancellationToken>((query, _) => sent.Add((GetClinicianLtvPlacementOutcomesQuery)query))
            .ReturnsAsync(new ClinicianLtvReportModel());

        await AssertOkResponse(await CreateGetRequest(ClinicianLtvUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));
        await AssertOkResponse(await CreateGetRequest(ClinicianLtvUrl("&top=50")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        Assert.Equal([20, 50], sent.Select(x => x.Top));
    }

    [Fact]
    public async Task ClinicianLtv_ResponseIsCamelCase_AndGrossProfitIsNullWithoutRates()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetClinicianLtvPlacementOutcomesQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClinicianLtvReportModel
            {
                CanViewRates = false, Summary = "Ranked by weeks",
                Rows = [new ClinicianLtvRowModel { Name = "Ann Lee", Assignments = 2, WeeksWorked = 26.5m, FirstStart = new DateOnly(2026, 1, 5), LastEnd = new DateOnly(2026, 7, 5) }],
            });

        var json = await (await CreateGetRequest(ClinicianLtvUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client)).Content.ReadAsStringAsync();

        Assert.Contains("\"canViewRates\":false", json);
        Assert.Contains("\"weeksWorked\":26.5", json);
        Assert.Contains("\"grossProfit\":null", json);
        Assert.Contains("\"hasUnratedAssignments\":false", json);
    }

    [Fact]
    public async Task ClinicianLtv_Unauthenticated_ReturnsUnauthorized()
        => await AssertUnauthorizedResponse(await CreateGetRequest(ClinicianLtvUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));

    [Fact]
    public async Task ClinicianLtv_WithoutViewAnalytics_ReturnsForbidden_AndNeverReachesTheService()
    {
        await AssertForbiddenResponse(await CreateGetRequest(ClinicianLtvUrl()).WithPermission(PermissionConstants.EditCandidates).SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetClinicianLtvPlacementOutcomesQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region [ PlacementMap (Chunk 68d) ]

    [Fact]
    public async Task PlacementMap_WithViewAnalyticsPermission_ReturnsOk_AndSendsIncludeFlowsOrFalse()
    {
        var sent = new List<GetPlacementMapAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetPlacementMapAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<PlacementMapReportModel>, CancellationToken>((query, _) => sent.Add((GetPlacementMapAnalyticsQuery)query))
            .ReturnsAsync(new PlacementMapReportModel());

        await AssertOkResponse(await CreateGetRequest(PlacementMapUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));
        await AssertOkResponse(await CreateGetRequest(PlacementMapUrl("&includeFlows=true")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        Assert.Equal([false, true], sent.Select(x => x.IncludeFlows));
    }

    [Fact]
    public async Task PlacementMap_ResponseIsCamelCase_AndGrossProfitIsNullWithoutRates()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetPlacementMapAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PlacementMapReportModel
            {
                CanViewRates = false, TotalHeads = 2, UnmappedFacilityCount = 1,
                Facilities = [new PlacementMapFacilityModel { Name = "Riverside", State = "OR", HeadsNow = 2, EndingBand = PlacementEndingBandConstants.Within30Days }],
            });

        var json = await (await CreateGetRequest(PlacementMapUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client)).Content.ReadAsStringAsync();

        Assert.Contains("\"canViewRates\":false", json);
        Assert.Contains("\"unmappedFacilityCount\":1", json);
        Assert.Contains("\"headsNow\":2", json);
        Assert.Contains("\"endingBand\":\"Within30Days\"", json);
        Assert.Contains("\"grossProfitPerWeek\":null", json);
        Assert.Contains("\"flows\":null", json);
    }

    [Fact]
    public async Task PlacementMap_Unauthenticated_ReturnsUnauthorized()
        => await AssertUnauthorizedResponse(await CreateGetRequest(PlacementMapUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));

    [Fact]
    public async Task PlacementMap_WithoutViewAnalytics_ReturnsForbidden_AndNeverReachesTheService()
    {
        await AssertForbiddenResponse(await CreateGetRequest(PlacementMapUrl()).WithPermission(PermissionConstants.EditCandidates).SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetPlacementMapAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region [ SourceRoi (Chunk 69) ]

    private static string SourceRoiUrl(string? from = null, string? to = null)
        => $"{DomainPath.Add(AnalyticsController.SourceRoiPath)}?x=1{(from == null ? "" : $"&from={from}")}{(to == null ? "" : $"&to={to}")}";

    private List<GetSourceRoiAnalyticsQuery> CaptureSourceRoi(SourceRoiReportModel? report = null)
    {
        var sent = new List<GetSourceRoiAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetSourceRoiAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<SourceRoiReportModel>, CancellationToken>((query, _) => sent.Add((GetSourceRoiAnalyticsQuery)query))
            .ReturnsAsync(report ?? new SourceRoiReportModel());
        return sent;
    }

    [Fact]
    public async Task SourceRoi_NeedsOnlyViewAnalytics_AndIsOkWithoutViewRates()
    {
        CaptureSourceRoi();

        await AssertOkResponse(await CreateGetRequest(SourceRoiUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));
        await AssertOkResponse(await CreateGetRequest(SourceRoiUrl()).WithPermission(PermissionConstants.ViewAnalytics, PermissionConstants.ViewRates).SendAsync(_client));
        await AssertForbiddenResponse(await CreateGetRequest(SourceRoiUrl()).WithPermission(PermissionConstants.ViewRates, PermissionConstants.ManageSourceSpend).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(SourceRoiUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));
    }

    [Fact]
    public async Task SourceRoi_WithoutParameters_SendsTheSixMonthsEndingThisMonth()
    {
        var sent = CaptureSourceRoi();

        await AssertOkResponse(await CreateGetRequest(SourceRoiUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        var query = Assert.Single(sent);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Assert.Equal(new DateOnly(today.Year, today.Month, 1).AddMonths(-5), query.From);
        Assert.Equal(new DateOnly(today.Year, today.Month, 1).AddMonths(1).AddDays(-1), query.To);
    }

    [Fact]
    public async Task SourceRoi_SnapsTheDaysToWholeMonths()
    {
        var sent = CaptureSourceRoi();

        await AssertOkResponse(await CreateGetRequest(SourceRoiUrl("2026-03-17", "2026-08-02")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        var query = Assert.Single(sent);
        Assert.Equal((new DateOnly(2026, 3, 1), new DateOnly(2026, 8, 31)), (query.From, query.To));
    }

    [Fact]
    public async Task SourceRoi_ThirteenMonths_AndFromAfterTo_Are422_BeforeTheService()
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CreateGetRequest(SourceRoiUrl("2025-03-01", "2026-03-31")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CreateGetRequest(SourceRoiUrl("2026-03-20", "2026-03-01")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client)).StatusCode);

        _mediator.Verify(x => x.Send(It.IsAny<GetSourceRoiAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SourceRoi_ResponseIsCamelCase_AndTheMoneyIsNullWithoutViewRates()
    {
        CaptureSourceRoi(new SourceRoiReportModel
        {
            CanViewMoney = false, MonthCount = 6, MinimumSampleSize = 5, ApplicationCount = 14,
            Rows = [new SourceRoiRowModel { SourceKey = "source:indeed", Name = "Indeed", ApplicationCount = 14, SubmittalCount = 5, StartCount = 2 }],
        });

        var json = await (await CreateGetRequest(SourceRoiUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client)).Content.ReadAsStringAsync();

        Assert.Contains("\"canViewMoney\":false", json);
        Assert.Contains("\"sourceKey\":\"source:indeed\"", json);
        Assert.Contains("\"startCount\":2", json);
        Assert.Contains("\"spend\":null", json);
        Assert.Contains("\"costPerStart\":null", json);
        Assert.Contains("\"gpPerDollar\":null", json);
        Assert.Contains("\"totalSpend\":null", json);
    }

    #endregion

    #region [ SupplyDemand (Chunk 66a) ]

    private static string SupplyDemandUrl(int? horizonDays = null)
        => $"{DomainPath.Add(AnalyticsController.SupplyDemandPath)}?x=1{(horizonDays == null ? "" : $"&horizonDays={horizonDays}")}";

    [Fact]
    public async Task SupplyDemand_WithViewAnalyticsPermission_ReturnsOk_AndSendsTheHorizon()
    {
        var sent = new List<GetSupplyDemandAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetSupplyDemandAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<SupplyDemandReportModel>, CancellationToken>((query, _) => sent.Add((GetSupplyDemandAnalyticsQuery)query))
            .ReturnsAsync(new SupplyDemandReportModel());

        await AssertOkResponse(await CreateGetRequest(SupplyDemandUrl(60)).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        Assert.Equal(60, Assert.Single(sent).HorizonDays);
    }

    [Fact]
    public async Task SupplyDemand_WithoutAHorizon_SendsThe30DayDefault()
    {
        var sent = new List<GetSupplyDemandAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetSupplyDemandAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<SupplyDemandReportModel>, CancellationToken>((query, _) => sent.Add((GetSupplyDemandAnalyticsQuery)query))
            .ReturnsAsync(new SupplyDemandReportModel());

        await AssertOkResponse(await CreateGetRequest(SupplyDemandUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        Assert.Equal(30, Assert.Single(sent).HorizonDays);
    }

    [Fact]
    public async Task SupplyDemand_ResponseIsCamelCaseWithStringEnums_AndANullWhereTheSupplyIsWithheld()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetSupplyDemandAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SupplyDemandReportModel
            {
                ReportType = ReportTypeConstants.Snapshot,
                HorizonDays = 30,
                MinimumSampleSize = 5,
                BenchCount = 9,
                StaleExcludedCount = 2,
                Rows = [new SupplyDemandRowModel { Key = "ICU", Name = "ICU", Supply = 7, Demand = 0 }],
                Columns = [new SupplyDemandColumnModel { Key = "TX", Name = "TX", Supply = 7, LicensedSupply = 7 }],
                Cells =
                [
                    new SupplyDemandCellModel { RowKey = "ICU", ColumnKey = "TX", Supply = 7, Demand = 0, Gap = 7, GapRatio = 1m, Band = SupplyDemandBandConstants.StrongSurplus },
                    new SupplyDemandCellModel { RowKey = "ICU", ColumnKey = "OR", Supply = null, SupplyWithheld = true, Demand = 2, DemandJobs = 1, Band = SupplyDemandBandConstants.Withheld },
                ],
            });

        var response = await CreateGetRequest(SupplyDemandUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);
        var json = await response.Content.ReadAsStringAsync();

        Assert.Contains("\"reportType\":\"Snapshot\"", json);
        Assert.Contains("\"horizonDays\":30", json);
        Assert.Contains("\"benchCount\":9", json);
        Assert.Contains("\"band\":\"StrongSurplus\"", json);
        Assert.Contains("\"band\":\"Withheld\"", json);
        Assert.Contains("\"supplyWithheld\":true", json);
        Assert.Contains("\"licensedSupply\":7", json);
        Assert.Contains("\"gapRatio\":1", json);
    }

    [Fact]
    public async Task SupplyDemand_Unauthenticated_ReturnsUnauthorized()
        => await AssertUnauthorizedResponse(await CreateGetRequest(SupplyDemandUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));

    [Fact]
    public async Task SupplyDemand_WithoutViewAnalytics_ReturnsForbidden_AndNeverReachesTheService()
    {
        await AssertForbiddenResponse(await CreateGetRequest(SupplyDemandUrl()).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetSupplyDemandAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region [ OpeningsFlow (Chunk 55d) ]

    [Fact]
    public async Task OpeningsFlow_WithViewAnalyticsPermission_ReturnsOk_AndSendsTheDates()
    {
        var sent = new List<GetOpeningsFlowAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetOpeningsFlowAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<OpeningsFlowReportModel>, CancellationToken>((query, _) => sent.Add((GetOpeningsFlowAnalyticsQuery)query))
            .ReturnsAsync(new OpeningsFlowReportModel());

        await AssertOkResponse(await CreateGetRequest(FlowUrl("2026-03-02", "2026-03-31"))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client));

        var query = Assert.Single(sent);
        Assert.Equal(new DateOnly(2026, 3, 2), query.From);
        Assert.Equal(new DateOnly(2026, 3, 31), query.To);
    }

    [Fact]
    public async Task OpeningsFlow_WithoutDates_DefaultsToThe26WeeksEndingThisWeek()
    {
        var sent = new List<GetOpeningsFlowAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetOpeningsFlowAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<OpeningsFlowReportModel>, CancellationToken>((query, _) => sent.Add((GetOpeningsFlowAnalyticsQuery)query))
            .ReturnsAsync(new OpeningsFlowReportModel());

        await AssertOkResponse(await CreateGetRequest(FlowUrl())
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client));

        var query = Assert.Single(sent);
        Assert.Equal(DayOfWeek.Monday, query.From.DayOfWeek);
        Assert.Equal(25 * 7, OpeningsFlowRules.MondayOf(query.To).DayNumber - query.From.DayNumber);
        Assert.InRange(query.To.DayNumber - DateOnly.FromDateTime(DateTime.UtcNow).DayNumber, -1, 1);
    }

    [Fact]
    public async Task OpeningsFlow_ResponseIsCamelCaseWithIsoDates()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetOpeningsFlowAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OpeningsFlowReportModel
            {
                ReportType = ReportTypeConstants.Activity,
                From = new DateOnly(2026, 3, 2),
                To = new DateOnly(2026, 3, 8),
                StartingBacklog = 4,
                Weeks = [new OpeningsFlowWeekModel { WeekStart = new DateOnly(2026, 3, 2), OpenedCount = 2, FilledCount = 1, OpenBacklog = 5, IsPartial = true }],
            });

        var response = await CreateGetRequest(FlowUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);
        var json = await response.Content.ReadAsStringAsync();

        Assert.Contains("\"reportType\":\"Activity\"", json);
        Assert.Contains("\"startingBacklog\":4", json);
        Assert.Contains("\"weekStart\":\"2026-03-02\"", json);
        Assert.Contains("\"isPartial\":true", json);
    }

    [Fact]
    public async Task OpeningsFlow_Unauthenticated_ReturnsUnauthorized()
        => await AssertUnauthorizedResponse(await CreateGetRequest(FlowUrl()).WithInvalidAuthorizationHeader().SendAsync(_client));

    [Fact]
    public async Task OpeningsFlow_WithoutViewAnalytics_ReturnsForbidden_AndNeverReachesTheService()
    {
        await AssertForbiddenResponse(await CreateGetRequest(FlowUrl()).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetOpeningsFlowAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region [ FileCompleteness (Chunk 70) ]

    private static string FileCompletenessUrl(string? month = null)
        => $"{DomainPath.Add(AnalyticsController.FileCompletenessPath)}?x=1{(month == null ? "" : $"&month={month}")}";

    private List<GetFileCompletenessAnalyticsQuery> CaptureFileCompleteness(FileCompletenessReportModel? report = null)
    {
        var sent = new List<GetFileCompletenessAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetFileCompletenessAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<FileCompletenessReportModel>, CancellationToken>((query, _) => sent.Add((GetFileCompletenessAnalyticsQuery)query))
            .ReturnsAsync(report ?? new FileCompletenessReportModel());
        return sent;
    }

    [Fact]
    public async Task FileCompleteness_NeedsOnlyViewAnalytics_NotViewCandidatesOrViewRates()
    {
        CaptureFileCompleteness();

        await AssertOkResponse(await CreateGetRequest(FileCompletenessUrl("2026-09")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));
        await AssertForbiddenResponse(await CreateGetRequest(FileCompletenessUrl("2026-09")).WithPermission(PermissionConstants.ViewCandidates, PermissionConstants.ViewRates).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(FileCompletenessUrl("2026-09")).WithInvalidAuthorizationHeader().SendAsync(_client));
    }

    [Fact]
    public async Task FileCompleteness_PassesTheMonthThrough_AndABlankOneAsAnEmptyString()
    {
        var sent = CaptureFileCompleteness();

        await AssertOkResponse(await CreateGetRequest(FileCompletenessUrl("2026-03")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));
        await AssertOkResponse(await CreateGetRequest(FileCompletenessUrl()).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        Assert.Equal(["2026-03", string.Empty], sent.Select(x => x.Month));
    }

    [Theory]
    [InlineData("2026-13")]
    [InlineData("september")]
    [InlineData("2999-01")]
    public async Task FileCompleteness_ABadOrFutureMonth_Is422_BeforeTheService(string month)
    {
        var response = await CreateGetRequest(FileCompletenessUrl(month)).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        _mediator.Verify(x => x.Send(It.IsAny<GetFileCompletenessAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task FileCompleteness_ResponseIsCamelCase_WithEnumsAsNames_AndTheSuppressedCountsNull()
    {
        CaptureFileCompleteness(new FileCompletenessReportModel
        {
            Month = new DateOnly(2026, 9, 1), CanViewFiles = false, MinimumSampleSize = 5, ShowMeasureIds = true,
            Strata = [new FileCompletenessStratumModel { AssignmentType = FileCompletenessAssignmentTypeConstants.Travel, Label = "Travel", MeasureId = "HCSS-7", Denominator = 4, IsSuppressed = true }],
            IncompleteFiles = [new IncompleteFileModel { CandidateName = "Ada", Gaps = [new FileGapModel { Component = FileComponentConstants.BackgroundCheck, Name = "Background check", Gap = FileGapConstants.LapsedDuringMonth }] }],
        });

        var json = await (await CreateGetRequest(FileCompletenessUrl("2026-09")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client)).Content.ReadAsStringAsync();

        Assert.Contains("\"showMeasureIds\":true", json);
        Assert.Contains("\"assignmentType\":\"Travel\"", json);
        Assert.Contains("\"measureId\":\"HCSS-7\"", json);
        Assert.Contains("\"numerator\":null", json);
        Assert.Contains("\"rate\":null", json);
        Assert.Contains("\"isSuppressed\":true", json);
        Assert.Contains("\"gap\":\"LapsedDuringMonth\"", json);
        Assert.Contains("\"canViewFiles\":false", json);
    }

    #endregion
}
