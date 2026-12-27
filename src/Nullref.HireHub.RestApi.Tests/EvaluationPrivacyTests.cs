using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Nullref.HireHub.Hosting.Authentication;

namespace Nullref.HireHub.RestApi.Tests;

/// <summary>
/// Chunk 67b, decision 9 (DATA-INSIGHTS-CHUNK67-SPEC.md): facility evaluations and Do Not Return are staff-only. A candidate must never learn they were rated or barred, and no integration partner or app contract may carry it.
///
/// <b>"Candidate-facing" is defined here, precisely</b>, as every controller of this assembly that a person without a staff sign-in can call:
/// (1) every controller under the candidate-hub route <c>api/v{version}/candidate</c> (the signed-in candidate: <c>CandidateHubController</c>, <c>CandidateMessageController</c>; the staff <c>candidates</c> API is not one, as <see cref="CandidateHubArchitectureTests"/> pins), and
/// (2) every controller marked <c>[AllowAnonymous]</c> on the class: the public routes (<c>PublicPortalController</c>, <c>PublicStaffActionController</c>, the career site, application, offer, scheduling, referral, candidate sign-in and the rest).
/// Every other controller is staff and may carry the data: the staff candidate record's <c>GET candidates/{id}/evaluation-summary</c> (<c>CandidateController</c>), the ticket's evaluation routes and the analytics report. For each candidate-facing action the response type and every type reachable
/// from it (properties, collections, nested models) must have no property named like <c>*Evaluation*</c>, <c>*DoNotReturn*</c>, <c>*WouldRehire*</c> or exactly <c>Rating</c>, and no type named like <c>*Evaluation*</c> or <c>*DoNotReturn*</c>.
/// The IntegrationApi and MobileApi are separate hosts this assembly does not reference, so their contracts are checked through the generated <c>openapi-v1.json</c> of each: no schema, property or other name mentions the data, with exactly one allowance, the <c>ManageDoNotReturn</c> permission value in
/// the MobileApi's permission list (it lists every permission, like <c>ManageClients</c>).
/// </summary>
public class EvaluationPrivacyTests
{
    private static readonly Regex CandidateRoute = new(@"^/?api/v\{version:apiVersion\}/candidate(/|$)", RegexOptions.IgnoreCase);

    private static bool IsCandidateHubController(Type controller)
        => controller.GetCustomAttributes<RouteAttribute>(inherit: true).Any(x => CandidateRoute.IsMatch(x.Template));

    private static bool IsAnonymousController(Type controller)
        => controller.GetCustomAttributes(inherit: true).Any(x => x is AllowAnonymousAttribute);

    private static IEnumerable<Type> Controllers()
        => typeof(ApiControllerBase).Assembly.GetTypes().Where(x => !x.IsAbstract && typeof(ControllerBase).IsAssignableFrom(x));

    private static List<Type> CandidateFacingControllers()
        => Controllers().Where(x => IsCandidateHubController(x) || IsAnonymousController(x)).ToList();

    private static IEnumerable<MethodInfo> Actions(Type controller)
        => controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(x => x.GetCustomAttributes<HttpMethodAttribute>(inherit: true).Any());

    private static bool IsForbiddenProperty(string name)
        => name.Contains("Evaluation", StringComparison.OrdinalIgnoreCase)
           || name.Contains("DoNotReturn", StringComparison.OrdinalIgnoreCase)
           || name.Contains("WouldRehire", StringComparison.OrdinalIgnoreCase)
           || name.Equals("Rating", StringComparison.OrdinalIgnoreCase);

    private static bool IsForbiddenTypeName(string name)
        => name.Contains("Evaluation", StringComparison.OrdinalIgnoreCase) || name.Contains("DoNotReturn", StringComparison.OrdinalIgnoreCase);

    /// <summary>The model types an action returns: the T of Task&lt;ActionResult&lt;T&gt;&gt; (nothing for an IActionResult or a file).</summary>
    private static IEnumerable<Type> ResponseTypes(MethodInfo action)
    {
        var type = action.ReturnType;
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>))
            type = type.GetGenericArguments()[0];
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ActionResult<>))
            yield return type.GetGenericArguments()[0];
    }

    private static void Walk(Type type, string path, HashSet<Type> seen, List<string> offenders)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments())
                Walk(argument, path, seen, offenders);
        }

        if (type.IsArray)
            Walk(type.GetElementType()!, path, seen, offenders);
        if (type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(object) || (type.Namespace?.StartsWith("System", StringComparison.Ordinal) ?? true))
            return;
        if (!seen.Add(type))
            return;

        if (IsForbiddenTypeName(type.Name))
            offenders.Add($"{path}: type {type.Name}");

        foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (IsForbiddenProperty(property.Name))
                offenders.Add($"{path}: {type.Name}.{property.Name}");
            Walk(property.PropertyType, $"{path} > {type.Name}.{property.Name}", seen, offenders);
        }
    }

    [Fact]
    public void TheCandidateFacingDefinition_CoversTheKnownControllers_AndLeavesTheStaffOnesOut()
    {
        var facing = CandidateFacingControllers();

        Assert.Contains(typeof(CandidateHubController), facing);
        Assert.Contains(typeof(CandidateMessageController), facing);
        Assert.Contains(typeof(PublicPortalController), facing);
        Assert.Contains(typeof(PublicStaffActionController), facing);
        Assert.Contains(typeof(PublicCandidateAuthController), facing);
        // Staff controllers: the candidate record (and its evaluation summary), the ticket (evaluation routes), the analytics report.
        Assert.DoesNotContain(typeof(CandidateController), facing);
        Assert.DoesNotContain(typeof(TicketController), facing);
        Assert.DoesNotContain(typeof(AnalyticsController), facing);
        Assert.DoesNotContain(typeof(AssignmentController), facing);
    }

    [Fact]
    public void NoResponseModelOfACandidateFacingController_CarriesEvaluationOrDoNotReturnData()
    {
        var offenders = new List<string>();
        foreach (var controller in CandidateFacingControllers())
        {
            foreach (var action in Actions(controller))
            {
                foreach (var response in ResponseTypes(action))
                    Walk(response, $"{controller.Name}.{action.Name}", [], offenders);
            }
        }

        Assert.True(offenders.Count == 0, "Candidate-facing responses must never carry evaluation or Do Not Return data (Chunk 67b, D9):" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void TheWalker_ActuallyFindsAForbiddenPropertyInAStaffModel_SoTheTestAboveIsNotVacuous()
    {
        var offenders = new List<string>();
        Walk(typeof(Nullref.HireHub.Services.Core.Features.Assignment.Models.AssignmentEvaluationsModel), "probe", [], offenders);
        Walk(typeof(Nullref.HireHub.Services.Core.Features.BoardSignals.Models.BoardCardSignalsModel), "probe", [], offenders);

        Assert.Contains(offenders, x => x.Contains("AssignmentEvaluationModel.DoNotReturn"));
        Assert.Contains(offenders, x => x.Contains("BoardCardSignalsModel.DoNotReturn"));
        Assert.Contains(offenders, x => x.Contains("AssignmentEvaluationModel.Rating"));
    }

    [Fact]
    public void TheStaffRoutesThatCarryTheData_AreNotAnonymousAndNotCandidateScheme()
    {
        foreach (var (controller, action) in new[] { (typeof(CandidateController), "GetEvaluationSummary"), (typeof(TicketController), "GetAssignmentEvaluations") })
        {
            var method = controller.GetMethod(action);
            Assert.NotNull(method);
            Assert.False(IsAnonymousController(controller));
            var authorize = controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true).Single();
            Assert.NotEqual(CandidateAuthDefaults.Scheme, authorize.AuthenticationSchemes);
        }
    }

    private static string SolutionDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !string.Equals(directory.Name, "src", StringComparison.Ordinal))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return directory!.FullName;
    }

    private static string OpenApiPath(string project) => Path.Combine(SolutionDirectory(), $"Nullref.HireHub.{project}", "openapi-v1.json");

    [Theory]
    [InlineData("IntegrationApi", false)]
    [InlineData("MobileApi", true)]
    public void TheOpenApiContractOfAnExternalHost_NeverMentionsDoNotReturnOrEvaluations_ExceptThePermissionValue(string project, bool listsEveryPermission)
    {
        var path = OpenApiPath(project);
        Assert.True(File.Exists(path), $"{path} not found");
        var text = File.ReadAllText(path);

        // The whole document, as text: the one allowance is the permission enum value of the MobileApi's permission list.
        var allowed = Regex.Matches(text, "\"ManageDoNotReturn\"").Count;
        Assert.Equal(listsEveryPermission ? 1 : 0, allowed);
        var rest = text.Replace("\"ManageDoNotReturn\"", "\"\"");
        Assert.DoesNotContain("DoNotReturn", rest, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Evaluation", rest, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("WouldRehire", rest, StringComparison.OrdinalIgnoreCase);

        // And by property name: nothing is called Rating, except the interviewer's scorecard rating of the MobileApi (an interview scorecard, unrelated to a facility's rating of a placement).
        using var document = JsonDocument.Parse(text);
        var ratings = document.RootElement.GetProperty("components").GetProperty("schemas").EnumerateObject()
            .Where(schema => schema.Name != "ScorecardSubmissionRatingModel" && schema.Value.TryGetProperty("properties", out _))
            .SelectMany(schema => schema.Value.GetProperty("properties").EnumerateObject().Select(property => $"{schema.Name}.{property.Name}"))
            .Where(x => x.EndsWith(".rating", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.Empty(ratings);
    }
}
