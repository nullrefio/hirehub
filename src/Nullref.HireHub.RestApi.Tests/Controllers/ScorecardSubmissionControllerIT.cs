using Nullref.HireHub.Services.Core.Features.Scorecard.Models;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// ScorecardSubmissionController (AGENTS.md Chunk 11 scorecards half) — List is gated
/// [HasPermission(SubmitScorecard, ViewScorecards)] (CheckPermissionFilter ORs the params array,
/// confirmed on the controller's own class doc comment), so it's tested with EACH permission
/// individually rather than only one, since that's the specific thing this controller's doc
/// comment calls out as non-obvious. GetMine/CreateOrUpdateMine/SubmitMine are all
/// [HasPermission(SubmitScorecard)] and additionally require InterviewKitId to resolve to a real
/// InterviewKit and the caller to be an InterviewPanelParticipant on its panel
/// (ScorecardSubmissionService.CreateOrUpdateMine) — arranged below by inserting those rows
/// directly into the seeded InMemory TenantDataContext, mirroring the scaffold's own worked
/// example, since there is no HTTP-reachable "create an interview kit + panel + participant"
/// flow simple enough to arrange through this controller alone.
/// </summary>
public class ScorecardSubmissionControllerIT : IntegrationTestBase
{
    public ScorecardSubmissionControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath(Guid kitId) => BaseUrl()
        .Add(ScorecardSubmissionController.InterviewKitsPath)
        .Add(kitId.ToString())
        .Add(ScorecardSubmissionController.ControllerMainPath);

    /// <summary>Forces TestUserProvisioner to create (or reuse) the fabricated user for exactly
    /// this permission set, via one harmless authenticated call, then looks that UserId back up
    /// from the same InMemory TenantDataContext by matching the manufactured Role's permission
    /// set — the only way to recover a UserId the test itself never chose. See this class's own
    /// doc comment; TODO: this discovery approach is specific to this controller's "mine"
    /// (caller-identity-scoped) actions and hasn't been needed/proven anywhere else in this
    /// batch — flagging as the one part of this file most worth a second look once a compiler is
    /// available.
    /// </summary>
    private async Task<Guid> GetOrCreateUserIdAsync(params PermissionConstants[] permissions)
    {
        await CreateGetRequest(DomainPath(Guid.NewGuid()))
            .WithPermission(permissions)
            .SendAsync(_client);

        using var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);
        var role = context.Role
            .Where(r => r.IsEditable)
            .AsEnumerable()
            .Single(r => r.Permissions.Count == permissions.Length && permissions.All(r.Permissions.Contains));
        return context.UserAccount.Single(u => u.RoleList.Contains(role.Id)).UserId;
    }

    private (Guid KitId, Guid PanelId) CreateInterviewKitForParticipant(Guid participantUserId)
    {
        using var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var stageId = context.PipelineStage.First(x => x.PipelineId == pipelineId).Id;

        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = $"{Guid.NewGuid():N}@example.com" };
        var job = new TenantEntity.Job { Title = "Engineer", PipelineId = pipelineId };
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

        var panel = new TenantEntity.InterviewPanel
        {
            TicketId = ticket.Id,
            ScheduledStart = DateTime.UtcNow.AddDays(1),
            ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1),
        };
        context.InterviewPanel.Add(panel);
        context.SaveChanges();

        context.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = panel.Id, UserId = participantUserId });

        var kit = new TenantEntity.InterviewKit { InterviewPanelId = panel.Id };
        context.InterviewKit.Add(kit);
        context.SaveChanges();

        return (kit.Id, panel.Id);
    }

    [Fact]
    public async Task List_WithSubmitScorecardPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath(Guid.NewGuid()))
            .WithPermission(PermissionConstants.SubmitScorecard)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task List_WithViewScorecardsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewScorecards)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task List_WithNeitherPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task List_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath(Guid.NewGuid()))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetMine_ForAnExistingDraftSubmission_ReturnsOk()
    {
        var userId = await GetOrCreateUserIdAsync(PermissionConstants.SubmitScorecard);
        var (kitId, _) = CreateInterviewKitForParticipant(userId);

        // CreateOrUpdateMine (PUT mine) is what actually creates the Draft row — used here only
        // as arrangement for GetMine, not asserted on its own (covered separately below).
        await CreatePutRequest($"{DomainPath(kitId)}/{ScorecardSubmissionController.MinePath}", new SaveScorecardSubmissionModel())
            .WithPermission(PermissionConstants.SubmitScorecard)
            .SendAsync(_client);

        var response = await CreateGetRequest($"{DomainPath(kitId)}/{ScorecardSubmissionController.MinePath}")
            .WithPermission(PermissionConstants.SubmitScorecard)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetMine_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath(Guid.NewGuid())}/{ScorecardSubmissionController.MinePath}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task CreateOrUpdateMine_AsAParticipant_ReturnsOk()
    {
        var userId = await GetOrCreateUserIdAsync(PermissionConstants.SubmitScorecard);
        var (kitId, _) = CreateInterviewKitForParticipant(userId);
        var model = new SaveScorecardSubmissionModel { GeneralNotes = "Looks strong." };

        var response = await CreatePutRequest($"{DomainPath(kitId)}/{ScorecardSubmissionController.MinePath}", model)
            .WithPermission(PermissionConstants.SubmitScorecard)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task CreateOrUpdateMine_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePutRequest($"{DomainPath(Guid.NewGuid())}/{ScorecardSubmissionController.MinePath}", new SaveScorecardSubmissionModel())
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task SubmitMine_WithOverallRecommendationSet_ReturnsOk()
    {
        var userId = await GetOrCreateUserIdAsync(PermissionConstants.SubmitScorecard);
        var (kitId, _) = CreateInterviewKitForParticipant(userId);

        await CreatePutRequest($"{DomainPath(kitId)}/{ScorecardSubmissionController.MinePath}", new SaveScorecardSubmissionModel
        {
            OverallRecommendation = ScorecardRatingConstants.StrongYes,
        }).WithPermission(PermissionConstants.SubmitScorecard).SendAsync(_client);

        var response = await CreatePostRequest($"{DomainPath(kitId)}/{ScorecardSubmissionController.MinePath}/{ScorecardSubmissionController.SubmitPath}", new { })
            .WithPermission(PermissionConstants.SubmitScorecard)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task SubmitMine_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest($"{DomainPath(Guid.NewGuid())}/{ScorecardSubmissionController.MinePath}/{ScorecardSubmissionController.SubmitPath}", new { })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }
}
