using Microsoft.Extensions.DependencyInjection;
using Nullref.Common.ModelBases;
using Nullref.HireHub.Hosting.BackgroundServices;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateAuth.Services;

/// <summary>CANDIDATE-HUB-PLAN.md §2.2 / D1 — the worker opens a scope per queued item, points it at
/// the request's tenant, and survives a failing item. Process is <c>internal</c> for this reason,
/// same as AutomationPollingBackgroundService.PollOnce.</summary>
public class CandidateLinkBackgroundServiceTests
{
    private sealed class RecordingSender(IUserContextService userContext, List<(Guid TenantId, string Email, string? Ip)> calls, List<CandidateLoginChannelConstants> channels, bool throwing) : ICandidateLinkSender
    {
        public Task Send(string emailNormalized, string? requestIp, CandidateLoginChannelConstants channel = CandidateLoginChannelConstants.Web)
        {
            calls.Add((userContext.TenantId, emailNormalized, requestIp));
            channels.Add(channel);
            return throwing ? throw new InvalidOperationException("boom") : Task.CompletedTask;
        }
    }

    private readonly List<(Guid TenantId, string Email, string? Ip)> _calls = [];
    private readonly List<CandidateLoginChannelConstants> _channels = [];
    private readonly CandidateLinkDispatcher _dispatcher = new();

    private CandidateLinkBackgroundService BuildWorker(bool throwing = false)
    {
        var services = new ServiceCollection();
        services.AddScoped<UserContextModel>();
        services.AddScoped<IUserContextService>(sp => sp.GetRequiredService<UserContextModel>());
        services.AddScoped<ICandidateLinkSender>(sp => new RecordingSender(sp.GetRequiredService<IUserContextService>(), _calls, _channels, throwing));
        return new CandidateLinkBackgroundService(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            _dispatcher,
            NullLogger<CandidateLinkBackgroundService>.Instance);
    }

    [Fact]
    public async Task Process_RunsTheSenderInAScopeForTheRequestsTenant()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var worker = BuildWorker();

        await worker.Process(new CandidateLinkRequest(tenantA, "a@example.com", "10.0.0.1"), CancellationToken.None);
        await worker.Process(new CandidateLinkRequest(tenantB, "b@example.com", null), CancellationToken.None);

        Assert.Equal([(tenantA, "a@example.com", (string?)"10.0.0.1"), (tenantB, "b@example.com", (string?)null)], _calls);
    }

    [Fact]
    public async Task Process_PassesTheRequestsChannelOnToTheSender()
    {
        var worker = BuildWorker();

        await worker.Process(new CandidateLinkRequest(Guid.NewGuid(), "a@example.com", null), CancellationToken.None);
        await worker.Process(new CandidateLinkRequest(Guid.NewGuid(), "b@example.com", null, CandidateLoginChannelConstants.Mobile), CancellationToken.None);

        Assert.Equal([CandidateLoginChannelConstants.Web, CandidateLoginChannelConstants.Mobile], _channels);
    }

    [Fact]
    public async Task Process_AFailingItemIsSwallowed()
    {
        var worker = BuildWorker(throwing: true);

        await worker.Process(new CandidateLinkRequest(Guid.NewGuid(), "a@example.com", null), CancellationToken.None);
        await worker.Process(new CandidateLinkRequest(Guid.NewGuid(), "b@example.com", null), CancellationToken.None);

        Assert.Equal(2, _calls.Count);
    }

    [Fact]
    public async Task ExecuteAsync_DrainsTheDispatcherAndStopsOnCancellation()
    {
        var tenant = Guid.NewGuid();
        var worker = BuildWorker();

        await worker.StartAsync(CancellationToken.None);
        _dispatcher.TryEnqueue(new CandidateLinkRequest(tenant, "a@example.com", null));
        for (var i = 0; i < 100 && _calls.Count == 0; i++)
            await Task.Delay(50);
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal(tenant, Assert.Single(_calls).TenantId);
    }
}
