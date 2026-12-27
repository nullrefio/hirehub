using MediatR;
using Moq;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// Base class for every controller integration test. Follows the reference project's pattern: controllers
/// are tested via mocked IMediator, with fake test data (Fake.* from Nullref.Common.Testing)
/// substituted for real feature service calls. Tests do NOT hit in-memory databases or real
/// business logic.
///
/// One class-scoped CustomWebApplicationFactory per concrete test class (via IClassFixture),
/// shared across all [Fact]/[Theory] cases in that class. The factory's ConfigureTestServices
/// registers a shared Mock&lt;IMediator&gt; that every request in the class will receive. A
/// protected _mediator field here allows each concrete test class to set up .Setup() mocks
/// per action being tested.
///
/// This contrasts with the scaffold's earlier in-memory-database approach (one factory PER TEST
/// METHOD, not per class), which has been superseded now that controllers use IMediator as the
/// central abstraction.
/// </summary>
public abstract class IntegrationTestBase : IntegrationTestBaseScaffold, IClassFixture<CustomWebApplicationFactory>, IDisposable
{
    protected const string BaseApiUrl = "api/v1/";

    /// <summary>Mirrors the JsonStringEnumConverter registered on the real MVC pipeline
    /// (Program.cs .AddJsonOptions) — HttpClient's own ReadFromJsonAsync&lt;T&gt; uses a fresh
    /// default JsonSerializerOptions with no enum converter, so any response containing an enum
    /// (e.g. JobModel.CompensationPeriod) serialized as a string by the server otherwise fails to
    /// deserialize client-side. Use this options instance whenever a response body includes an
    /// enum property.</summary>
    protected static readonly System.Text.Json.JsonSerializerOptions EnumAwareJsonOptions = new()
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    protected readonly CustomWebApplicationFactory _factory;
    protected readonly HttpClient _client;
    protected readonly Mock<IMediator> _mediator;

    protected IntegrationTestBase(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(outputHelper)
    {
        // Use the shared, class-scoped factory (unlike the earlier scaffold, which created a
        // brand new one per test instance). Since IMediator is mocked, there's no database
        // pollution across tests within the same class.
        _factory = factory;
        _client = _factory.CreateClient();
        _mediator = _factory.GetMediatorMock();
        // The factory (and therefore its Mock<IMediator>) is shared across every [Fact] in the
        // class via IClassFixture — Moq setups from one test otherwise persist and leak into
        // later tests in the same class (e.g. a "ThrowsAsync" setup for an unknown-id case would
        // still be active for a later happy-path test against the same request type). Reset()
        // clears configured setups/invocations for a fresh mock per test while leaving the
        // DefaultValueProvider (set once in the factory's constructor) intact.
        _mediator.Reset();
        _mediator.DefaultValueProvider = new MediatorSendDefaultValueProvider();
    }

    public void Dispose()
    {
        _client.Dispose();
        // DO NOT dispose _factory here - it's a class-scoped IClassFixture that xUnit manages
        // Disposing it in this method breaks subsequent tests in the same test class
        GC.SuppressFinalize(this);
    }

    /// <summary>The "api/v1/" root every controller's DomainPath is built from — see each
    /// concrete class's own `private static TestUrl DomainPath => BaseUrl().Add(XyzController
    /// .ControllerMainPath);` convention.</summary>
    protected static TestUrl BaseUrl() => new TestUrl(BaseApiUrl);

    ///// <summary>
    ///// Override AssertOkResponse to handle both JSON objects and arrays. The base implementation
    ///// only handles objects, causing failures for endpoints that return lists.
    ///// </summary>
    //protected async Task<JToken> AssertOkResponse(HttpResponseMessage response)
    //{
    //    Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);

    //    var content = await response.Content.ReadAsStringAsync();
    //    var trimmed = content.Trim();

    //    if (string.IsNullOrEmpty(trimmed))
    //    {
    //        return JObject.Parse("{}");
    //    }

    //    // Try to parse as JSON (either object or array)
    //    try
    //    {
    //        if (trimmed.StartsWith('['))
    //        {
    //            return JArray.Parse(trimmed);
    //        }
    //        else
    //        {
    //            return JObject.Parse(trimmed);
    //        }
    //    }
    //    catch (Exception ex)
    //    {
    //        throw new InvalidOperationException($"Response body is not valid JSON: {content}", ex);
    //    }
    //}
}
