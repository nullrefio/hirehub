using Nullref.Common.SwaggerGeneration;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>
/// Writes the MobileApi's OpenAPI document to <c>src/Nullref.HireHub.MobileApi/openapi-v1.json</c> (like the IntegrationApi), the file the Dart
/// models are checked against for drift. In a Release build it fails when the committed file is out of date; in Debug it just rewrites it,
/// so a developer commits the diff. The test-only <see cref="ProbeController"/> is hidden from the document.
/// </summary>
public class OpenApiDocumentTests : IClassFixture<MobileApiFactory>
{
    private readonly HttpClient _client;

    public OpenApiDocumentTests(MobileApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task OutputApi()
    {
        var generator = new JsonGenerator();
        var outputPath = Path.Combine(GetSolutionDirectory(), "Nullref.HireHub.MobileApi", "openapi-v1.json");
        var result = await generator.Generate(new JsonGeneratorConfiguration
        {
            Client = _client,
            SwaggerFile = outputPath,
            SwaggerUrl = "swagger/v1/swagger.json",
        });

        if (result.WasOverwrite)
        {
#if !DEBUG
            Assert.Fail("openapi-v1.json is not up to date: run the MobileApi.Tests in Debug and commit the regenerated file.");
#endif
        }

        Assert.True(File.Exists(outputPath));
    }

    [Fact]
    public async Task TheDocument_ContainsTheAnonymousEndpoints_AndNotTheProbe()
    {
        var text = await _client.GetStringAsync("swagger/v1/swagger.json");

        Assert.Contains("/api/v1/meta/app-config", text);
        Assert.Contains("/api/v1/ping", text);
        Assert.DoesNotContain("/api/v1/probe", text);
    }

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
