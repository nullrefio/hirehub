using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>A clock the test moves by hand (the failed-authentication limiter's windows).</summary>
public sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset _now = new(2026, 9, 30, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>The real host with small IntegrationLimits so a limit can be reached with a handful of requests, and a clock the test controls.</summary>
public class SmallLimitsFactory : IntegrationApiFactory
{
    public readonly ManualTimeProvider Clock = new();

    protected virtual IEnumerable<KeyValuePair<string, string?>> Limits =>
    [
        new("IntegrationLimits:RequestsPerMinute", "1"),   // one token a minute: after the burst nothing comes back during a test
        new("IntegrationLimits:Burst", "3"),
        new("IntegrationLimits:UploadsPerMinute", "2"),
        new("IntegrationLimits:FailedAuthenticationsPerMinute", "3"),
    ];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(Limits));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }
}

/// <summary>The real host on a REAL Kestrel server (a loopback port), not TestServer: the only way to see Kestrel's own request-body limit
/// (TestServer does not implement IHttpMaxRequestBodySizeFeature). <c>CreateClient()</c> then talks HTTP over a socket.</summary>
public class KestrelIntegrationApiFactory : IntegrationApiFactory
{
    public KestrelIntegrationApiFactory()
    {
        UseKestrel(0);
    }
}
