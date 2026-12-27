namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// InterviewKitController. Create/Update are [HasPermission(ManageJobs)] - straightforward
/// 401/403 coverage, same as every other write action in this batch. Get has NO [HasPermission]
/// attribute at all: it manually resolves panelId -&gt; ticketId (IInterviewKitService
/// .GetTicketIdForPanel) and then calls IJobAuthorizationService.HasResourcePermission itself
/// (see the controller's own doc comment for why [HasJobPermission] doesn't fit here). When the
/// panel doesn't exist, GetTicketIdForPanel returns null and CanReadPanel short-circuits to
/// false -&gt; Forbid() - deterministically, for ANY caller, without needing a real
/// Job/Ticket/InterviewPanel/Scorecard fixture chain. That gives a genuine, fixture-free 403 case
/// this class uses below.
///
/// TODO: true happy-path 200s are NOT covered for any of the three actions here. Get's 200 case
/// needs a real Ticket -> Job chain plus a job-scoped role assignment that satisfies
/// IJobAuthorizationService.HasResourcePermission(..., ViewCandidates) for the fake test user;
/// Create/Update's 200 cases need a real InterviewPanel (pointing at a real Ticket/Job) AND a
/// Scorecard already defined on that job (InterviewKitService.Create/Update both reject with no
/// Scorecard). None of that fixture chain exists anywhere in this batch, and getting every FK
/// and job-role-assignment shape exactly right without a compiler felt like a real risk of
/// silently-wrong test data rather than a real regression check - left for a follow-up agent
/// with SDK/compiler access, per the scaffold's "smaller number of well-chosen tests" guidance.
/// </summary>
public class InterviewKitControllerIT : IntegrationTestBase
{
    public InterviewKitControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    // ControllerMainPath is "interview-panels/{panelId:guid}/kit" - the {panelId:guid} route
    // template segment is baked into the const itself, so DomainPath can't use it directly the
    // way every other controller's flat ControllerMainPath does. Build the concrete path with a
    // real panelId inline at each call site instead.
    private static string KitPath(Guid panelId) => $"{BaseUrl()}interview-panels/{panelId}/kit";

    #region [ Get ]

    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(KitPath(Guid.NewGuid()))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Get_PanelDoesNotExist_ReturnsForbidden()
    {
        // No [HasPermission] gate exists on this action - any authenticated caller reaches
        // CanReadPanel, which resolves this (non-existent) panelId to a null ticketId and
        // short-circuits to Forbid() without ever consulting IJobAuthorizationService. See this
        // class's own doc comment.
        var response = await CreateGetRequest(KitPath(Guid.NewGuid()))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    // TODO: true happy-path 200 not covered - see class doc comment.

    #endregion

    #region [ Create ]

    [Fact]
    public async Task Create_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new { Name = "Kit", FocusAttributeIds = Array.Empty<Guid>(), CustomQuestions = Array.Empty<object>() };

        var response = await CreatePostRequest(KitPath(Guid.NewGuid()), model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Create_WithWrongPermission_ReturnsForbidden()
    {
        var model = new { Name = "Kit", FocusAttributeIds = Array.Empty<Guid>(), CustomQuestions = Array.Empty<object>() };

        // CheckPermissionFilter 403s before the (non-existent) panel is ever loaded, so no
        // fixture is needed for this case.
        var response = await CreatePostRequest(KitPath(Guid.NewGuid()), model)
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    // TODO: true happy-path 200 not covered - see class doc comment.

    #endregion

    #region [ Update ]

    [Fact]
    public async Task Update_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new { Name = "Kit", FocusAttributeIds = Array.Empty<Guid>(), CustomQuestions = Array.Empty<object>() };

        var response = await CreatePutRequest(KitPath(Guid.NewGuid()), model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Update_WithWrongPermission_ReturnsForbidden()
    {
        var model = new { Name = "Kit", FocusAttributeIds = Array.Empty<Guid>(), CustomQuestions = Array.Empty<object>() };

        var response = await CreatePutRequest(KitPath(Guid.NewGuid()), model)
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    // TODO: true happy-path 200 not covered - see class doc comment.

    #endregion
}
