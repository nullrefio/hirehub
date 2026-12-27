using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nullref.Common.SwaggerGeneration;
using Nullref.HireHub.IntegrationApi.OpenApi;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>
/// Writes the IntegrationApi's OWN public OpenAPI document to <c>src/Nullref.HireHub.IntegrationApi/openapi-v1.json</c> (INTEGRATION-API-SPEC.md
/// section 8, Chunk 46f), the file a board's developers can be given. Same Nullref <c>JsonGenerator</c> as RestApi.Tests' <c>ApiSpecTest</c>, with two
/// differences that are the spec's: it does NOT regenerate the Angular client (this API never feeds the website), and in a Release build it fails
/// when the committed file is out of date (in Debug it just rewrites it, so a developer commits the diff). The document is generated from the
/// real host with the test-only <see cref="ProbeController"/> hidden.
/// </summary>
public class OpenApiDocumentTests : IClassFixture<IntegrationApiFactory>
{
    private readonly HttpClient _client;

    public OpenApiDocumentTests(IntegrationApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task OutputApi()
    {
        var generator = new JsonGenerator();
        var outputPath = Path.Combine(GetSolutionDirectory(), "Nullref.HireHub.IntegrationApi", "openapi-v1.json");
        var result = await generator.Generate(new JsonGeneratorConfiguration
        {
            Client = _client,
            SwaggerFile = outputPath,
            SwaggerUrl = "swagger/v1/swagger.json",
        });

        if (result.WasOverwrite)
        {
#if !DEBUG
            Assert.Fail("openapi-v1.json is not up to date: run the IntegrationApi.Tests in Debug and commit the regenerated file.");
#endif
        }

        await GenerateCSharpClientApi(outputPath);
    }

    /// <summary>
    /// Regenerates <c>Nullref.HireHub.IntegrationApi.ApiClient/model.g.cs</c> (the NuGet client boards reference) from <c>openapi-v1.json</c>, like
    /// the reference project's and Geolocation's <c>ApiSpecTest</c>. Same input gives byte-identical output, so it runs in Debug and Release; never edit model.g.cs by hand.
    /// </summary>
    private static async Task GenerateCSharpClientApi(string swaggerFile)
    {
        var config = new ClientConfig
        {
            DefaultNamespace = ClientProjectFolder,
            SwaggerFile = swaggerFile,
            GeneratedFile = Path.Combine(GetSolutionDirectory(), ClientProjectFolder, "model.g.cs"),
        };
        var generator = new ClientGenerator();
        generator.BeforeWrite += (_, args) => args.Contents = ApiClientPostProcessor.Apply(args.Contents);
        await generator.Generate(config);
        Assert.True(File.Exists(config.GeneratedFile));
    }

    private const string ClientProjectFolder = "Nullref.HireHub.IntegrationApi.ApiClient";

    private async Task<JsonElement> Document()
    {
        using var stream = await _client.GetStreamAsync("swagger/v1/swagger.json");
        return (await JsonDocument.ParseAsync(stream)).RootElement.Clone();
    }

    private static IEnumerable<(string Method, string Path, JsonElement Operation)> Operations(JsonElement document)
    {
        foreach (var path in document.GetProperty("paths").EnumerateObject())
            foreach (var operation in path.Value.EnumerateObject())
                yield return (operation.Name, path.Name, operation.Value);
    }

    [Fact]
    public async Task TheDocument_DescribesAuthentication_WithTheRealBearerScheme_AndNoPlaceholders()
    {
        var document = await Document();

        var scheme = document.GetProperty("components").GetProperty("securitySchemes").GetProperty("ApiToken");
        Assert.Equal("http", scheme.GetProperty("type").GetString());
        Assert.Equal("bearer", scheme.GetProperty("scheme").GetString());
        Assert.False(document.GetProperty("components").GetProperty("securitySchemes").TryGetProperty("oauth2", out _));
        Assert.Equal("ApiToken", Assert.Single(document.GetProperty("security").EnumerateArray()).EnumerateObject().Single().Name);
        Assert.False(document.GetProperty("info").TryGetProperty("license", out _));
        var description = document.GetProperty("info").GetProperty("description").GetString()!;
        foreach (var topic in new[] { "## Authentication", "## Conventions", "## Errors", "## Limits", "## Correlation", "X-Correlation-Id", "429", "413", "payload_too_large", "rate_limit_exceeded", "sourceUpdatedAt", "Retry-After" })
            Assert.Contains(topic, description);
        Assert.Equal(["Ping", "Company", "Job", "Posting", "Candidate", "User", "Application", "Assignment"], document.GetProperty("tags").EnumerateArray().Select(x => x.GetProperty("name").GetString()!));
        Assert.All(document.GetProperty("tags").EnumerateArray(), tag => Assert.False(string.IsNullOrWhiteSpace(tag.GetProperty("description").GetString())));
    }

    [Fact]
    public async Task EveryOperation_DocumentsItsErrorsWithTheStableProblemShape_AndTheCorrelationHeader()
    {
        var document = await Document();

        foreach (var (method, path, operation) in Operations(document))
        {
            var responses = operation.GetProperty("responses");
            foreach (var status in new[] { "401", "403", "429" })
                Assert.True(responses.TryGetProperty(status, out _), $"{method} {path} lacks {status}");

            foreach (var response in responses.EnumerateObject())
            {
                Assert.True(response.Value.GetProperty("headers").TryGetProperty("X-Correlation-Id", out _), $"{method} {path} {response.Name} lacks the correlation header");
                if (int.Parse(response.Name) >= 400 && response.Name != "401")
                    Assert.EndsWith("/IntegrationProblem", response.Value.GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
            }

            Assert.True(responses.GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _), $"{method} {path}: 429 lacks Retry-After");
            if (operation.TryGetProperty("requestBody", out _))
            {
                Assert.True(responses.TryGetProperty("413", out _), $"{method} {path} has a body but no 413");
                Assert.True(responses.TryGetProperty("422", out _), $"{method} {path} has a body but no 422");
            }

            Assert.Contains(operation.GetProperty("parameters").EnumerateArray(), x => x.GetProperty("name").GetString() == "X-Correlation-Id" && x.GetProperty("in").GetString() == "header");
        }

        Assert.False(document.GetProperty("components").GetProperty("schemas").TryGetProperty("ProblemDetails", out _), "the framework ProblemDetails schema was replaced by IntegrationProblem");
    }

    [Fact]
    public async Task Parameters_AreDescribed_CamelCased_AndTheExternalIdHasItsPattern()
    {
        var document = await Document();

        foreach (var (method, path, operation) in Operations(document))
        {
            foreach (var parameter in operation.GetProperty("parameters").EnumerateArray())
            {
                var name = parameter.GetProperty("name").GetString()!;
                Assert.NotEqual("UpdatedSinceUtc", name);
                Assert.True(char.IsLower(name[0]) || name.StartsWith("X-"), $"{method} {path}: {name}");
                Assert.False(string.IsNullOrWhiteSpace(parameter.GetProperty("description").GetString()), $"{method} {path}: {name} has no description");
                if (name == "externalId")
                    Assert.Equal("^[A-Za-z0-9._:-]{1,100}$", parameter.GetProperty("schema").GetProperty("pattern").GetString());
            }
        }
    }

    [Fact]
    public async Task EveryPropertyOfEveryModel_IsDescribed_AndNothingInternalLeaksIntoTheDocument()
    {
        var text = await _client.GetStringAsync("swagger/v1/swagger.json");
        // A duplicate key (two "description"s on one property) is valid for System.Text.Json by default but Swagger UI refuses to render the document.
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowDuplicateProperties = false });

        foreach (var schema in document.RootElement.GetProperty("components").GetProperty("schemas").EnumerateObject())
        {
            if (!schema.Value.TryGetProperty("properties", out var properties))
                continue;
            foreach (var property in properties.EnumerateObject())
                Assert.False(string.IsNullOrWhiteSpace(property.Value.GetProperty("description").GetString()), $"{schema.Name}.{property.Name} has no description");
        }

        foreach (var internalWord in new[] { "Chunk", "owner decision", "INTEGRATION-API-SPEC", "46a", "46b", "46c", "46d", "46e", "46f" })
            Assert.DoesNotContain(internalWord, text, StringComparison.OrdinalIgnoreCase);
    }

    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() }, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    [Fact]
    public async Task EveryExample_IsAcceptedByTheModelItDocuments()
    {
        var document = await Document();
        var schemas = document.GetProperty("components").GetProperty("schemas");
        var modelTypes = typeof(Nullref.HireHub.Services.Core.Features.Integration.Models.IntegrationJobModel).Assembly.GetTypes()
            .Concat(typeof(Nullref.HireHub.IntegrationApi.Models.PingModel).Assembly.GetTypes())
            .Where(x => IntegrationSchemaFilter.Examples.ContainsKey(x.Name))
            .ToDictionary(x => x.Name);

        Assert.Equal(IntegrationSchemaFilter.Examples.Keys.Order(), modelTypes.Keys.Order());
        foreach (var (name, json) in IntegrationSchemaFilter.Examples)
        {
            // It is in the document ...
            Assert.True(schemas.GetProperty(name).TryGetProperty("example", out _), $"{name} has no example in the document");

            // ... and the model accepts it: it deserialises (unknown members are an error), and a request model validates.
            var model = JsonSerializer.Deserialize(json, modelTypes[name], WireOptions);
            Assert.NotNull(model);
            if (name.StartsWith("Upsert", StringComparison.Ordinal) || name.StartsWith("Withdraw", StringComparison.Ordinal))
            {
                var results = new List<ValidationResult>();
                Assert.True(Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true),
                    $"{name}: {string.Join("; ", results.Select(x => x.ErrorMessage))}");
            }
        }
    }

    /// <summary>Walks up from the test run directory (bin/Debug/netX.Y/...) to the "src" folder every project lives under, like ApiSpecTest.</summary>
    internal static string GetSolutionDirectory()
    {
        var directoryInfo = Directory.GetParent(Environment.CurrentDirectory);
        while (directoryInfo is not null && !string.Equals(directoryInfo.Name, "src", StringComparison.Ordinal))
        {
            Assert.NotNull(directoryInfo.Parent);
            directoryInfo = directoryInfo.Parent;
        }

        Assert.NotNull(directoryInfo);
        return directoryInfo!.FullName;
    }
}
