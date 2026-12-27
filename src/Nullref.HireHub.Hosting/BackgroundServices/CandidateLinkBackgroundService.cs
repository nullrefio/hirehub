using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;

namespace Nullref.HireHub.Hosting.BackgroundServices;

/// <summary>
/// Drains <see cref="ICandidateLinkDispatcher"/> and does the real work of a candidate
/// "email me a sign-in link" request after the HTTP response has already been sent
/// (CANDIDATE-HUB-PLAN.md §2.2 / decision D1), so the response time cannot tell a matching email
/// from a non-matching one.
///
/// Lives in Hosting because BOTH hosts run it: the RestApi (the website's request-link) and the MobileApi (the app's). Each host has its own
/// in-process dispatcher channel, and nothing here needs a distributed lock. Same DI-lifetime shape as the RestApi's AutomationPollingBackgroundService: this class is a
/// singleton, so it takes only <see cref="IServiceScopeFactory"/> and opens one fresh scope per
/// queued item, setting <see cref="IUserContextService.TenantId"/> first so the scoped
/// TenantDataContext resolves the request's tenant. A failure on one item is logged (tenant id
/// only, never the email) and never stops the loop. Items are handled one at a time.
/// </summary>
public class CandidateLinkBackgroundService(
    IServiceScopeFactory scopeFactory,
    ICandidateLinkDispatcher dispatcher,
    ILogger<CandidateLinkBackgroundService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var request in dispatcher.Reader.ReadAllAsync(stoppingToken))
            {
                await Process(request, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    /// <summary><c>internal</c> so Services.Core.Tests can drive one item without a running host.</summary>
    internal async Task Process(CandidateLinkRequest request, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();

            var userContext = scope.ServiceProvider.GetRequiredService<IUserContextService>();
            userContext.TenantId = request.TenantId;
            userContext.IpAddress = request.RequestIp;

            var sender = scope.ServiceProvider.GetRequiredService<ICandidateLinkSender>();
            await sender.Send(request.EmailNormalized, request.RequestIp, request.Channel);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "CandidateLinkBackgroundService: failed to handle a sign-in link request for tenant {TenantId}; continuing.", request.TenantId);
        }
    }
}
