using System.Diagnostics;
using Nullref.Common.SwaggerGeneration;

namespace Nullref.HireHub.RestApi.Tests;

/// <summary>
/// Regenerates <c>swagger.json</c> for <see cref="Nullref.HireHub.RestApi"/> and the Angular
/// TypeScript API client checked into <see cref="AngularProjectFolder"/>, mirroring the reference project's
/// own <c>Reference.RestApi.Tests/ApiSpecTest.cs</c> (same
/// <c>Nullref.Common.SwaggerGeneration.JsonGenerator</c>/<c>JsonGeneratorConfiguration</c> API,
/// confirmed by inspecting the pinned <c>Nullref.Common.SwaggerGeneration</c> package directly —
/// HireHub has no dotnet SDK available in this environment to compile-check this file, so treat
/// it as source-verified rather than run-verified, same caveat this project's own AGENTS.md
/// already carries).
///
/// Two differences from the reference template, both because HireHub's own infrastructure
/// differs, not because the generation pattern changed:
///   - <see cref="CustomWebApplicationFactory"/> here is <c>WebApplicationFactory&lt;Program&gt;</c>
///     directly (HireHub has one entry point), not generic over a Startup type the way
///     the reference project's factory is, so this fixture is <c>IClassFixture&lt;CustomWebApplicationFactory&gt;</c>
///     rather than <c>IClassFixture&lt;CustomWebApplicationFactory&lt;Startup&gt;&gt;</c>.
///   - The swagger document URL is <c>swagger/v1/swagger.json</c>, not
///     <c>api/swagger/v1/swagger.json</c> — confirmed by reading
///     <c>ServiceInstallers/SwaggerVersioningInstaller.cs</c>: it wires plain Swashbuckle
///     (<c>AddSwaggerGen</c>/<c>UseSwagger</c>) with no custom route prefix, unlike the reference project's
///     <c>Nullref.Common.SwaggerConfiguration</c>-based setup, so Swashbuckle's default route
///     template applies.
///
/// There is also no shared <c>Infrastructure.Testing</c> project in this repo the way the reference project
/// has one (<c>Reference.Infrastructure.Testing</c>), so <see cref="GetSolutionDirectory"/>
/// is inlined below rather than referenced from one — same walk-up-to-"src" implementation as
/// the reference project's <c>Infrastructure.Testing.TestingExtensions.GetSolutionDirectory()</c>.
/// </summary>
public class ApiSpecTest : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly ITestOutputHelper _outputHelper;
    private const string AngularProjectFolder = "Nullref.HireHub.Website";

    public ApiSpecTest(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
    {
        _outputHelper = outputHelper;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task OutputApi()
    {
        var generator = new JsonGenerator();
        var solutionDirectory = GetSolutionDirectory();
        var outputPath = Path.Combine(solutionDirectory, AngularProjectFolder, "swagger.json");
        var config = new JsonGeneratorConfiguration
        {
            Client = _client,
            SwaggerFile = outputPath,
            SwaggerUrl = "swagger/v1/swagger.json",
        };
        var result = await generator.Generate(config);

        if (result.WasOverwrite)
        {
#if !DEBUG
            Assert.Fail("Swagger document is not up to date");
#endif
        }
#if DEBUG
        GenerateTypescriptApi();
#endif
    }

    private static void GenerateTypescriptApi()
    {
        var specPath = Path.Combine(GetSolutionDirectory(), AngularProjectFolder);
        var info = new ProcessStartInfo("npm")
        {
            Arguments = "run generate:test",
            CreateNoWindow = false,
            UseShellExecute = true,
            RedirectStandardOutput = false,
            RedirectStandardError = false,
            WorkingDirectory = specPath,
        };

        var process = Process.Start(info);
        process.EnableRaisingEvents = true;
        process.WaitForExit(1000 * 20); // wait up to 20 seconds
    }

    /// <summary>
    /// Walks up from the test run directory (bin/Debug/netX.Y/...) to the "src" folder every
    /// project lives under — same logic as the reference project's
    /// Infrastructure.Testing.TestingExtensions.GetSolutionDirectory(), inlined here since
    /// HireHub has no equivalent shared project to pull it from (see class doc comment above).
    /// </summary>
    private static string GetSolutionDirectory()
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
