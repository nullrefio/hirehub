using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Models;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;

public interface ICandidateAuthService
{
    /// <summary>Validates the email and queues the real work for the background worker. Returns as
    /// soon as the request is queued and never reveals whether the email matched a Candidate.</summary>
    [CommandMethod]
    Task RequestLink(RequestCandidateLinkModel model);

    /// <summary>Exchanges an emailed token for a candidate session. Throws
    /// <see cref="CandidateLinkInvalidException"/> for every failure (unknown, expired, already
    /// used, another tenant's, malformed), deliberately indistinguishable to the caller.</summary>
    [CommandMethod]
    Task<CandidateSessionModel> Verify(VerifyCandidateLinkModel model);

    /// <summary>DEMO SITE ONLY. Mints real single-use sign-in tokens for up to
    /// <see cref="CandidateAuthService.MaxDemoLinks"/> sample candidates of the ambient tenant (server
    /// picks them; nothing is accepted from the caller). Throws
    /// <see cref="DemoCandidateLinksDisabledException"/> unless <c>DemoSite:CandidateLinksEnabled</c> is true.
    /// Writes CandidateLoginToken rows, hence a command.</summary>
    [CommandMethod]
    Task<List<DemoCandidateLinkModel>> GetDemoLinks();
}

/// <summary>Demo candidate links are switched off (the default). PublicCandidateAuthController maps
/// it to a bare 404 so production exposes nothing.</summary>
public sealed class DemoCandidateLinksDisabledException() : Exception("Demo candidate links are not enabled.");

/// <summary>A sign-in token that cannot be exchanged, for any reason. PublicCandidateAuthController
/// maps it to a bare 400 so the response carries no hint about which check failed.</summary>
public sealed class CandidateLinkInvalidException() : Exception("The sign-in link is invalid or has expired.");

/// <summary>
/// The anonymous magic-link surface (CANDIDATE-HUB-PLAN.md §2.2). Plain ServiceBase: the tenant is
/// the one PublicTenantResolutionMiddleware resolved from the route slug, so a token issued for
/// tenant A can never be redeemed against slug B (the lookup runs in B's schema and finds nothing).
/// </summary>
[ScopedLifetime]
public class CandidateAuthService(
    IServiceConfiguration serviceConfiguration,
    AdminDataContextType adminContext,
    ICandidateLinkDispatcher dispatcher,
    ICandidateTokenService candidateTokenService,
    IConfiguration configuration)
    : ServiceBase(serviceConfiguration), ICandidateAuthService
{
    public const string DemoLinksEnabledConfigKey = "DemoSite:CandidateLinksEnabled";
    public const int MaxDemoLinks = 3;
    public static readonly TimeSpan DemoLinkLifetime = TimeSpan.FromMinutes(60);

    public Task RequestLink(RequestCandidateLinkModel model)
    {
        model.Validate();

        var tenantId = UserContextService.TenantId;
        if (tenantId == Guid.Empty)
            return Task.CompletedTask;

        var accepted = dispatcher.TryEnqueue(new CandidateLinkRequest(
            tenantId,
            model.Email.Trim().ToLowerInvariant(),
            UserContextService.IpAddress));

        if (!accepted)
            _logger.LogWarning("Candidate sign-in link queue is full; dropped a request for tenant {TenantId}.", tenantId);

        return Task.CompletedTask;
    }

    public async Task<CandidateSessionModel> Verify(VerifyCandidateLinkModel model)
    {
        var tenantId = UserContextService.TenantId;
        if (tenantId == Guid.Empty || string.IsNullOrWhiteSpace(model?.Token))
            throw new CandidateLinkInvalidException();

        var now = DateTime.UtcNow;
        var hash = CandidateLoginTokenHasher.Hash(model.Token.Trim());

        var row = await TenantContext.CandidateLoginToken
            .FirstOrDefaultAsync(x => x.TokenHash == hash && x.ConsumedAt == null && x.ExpiresAt > now);
        if (row == null)
            throw new CandidateLinkInvalidException();

        var slug = await adminContext.Tenant.AsNoTracking()
            .Where(x => x.Id == tenantId)
            .Select(x => x.Slug)
            .FirstOrDefaultAsync();
        if (string.IsNullOrEmpty(slug))
            throw new CandidateLinkInvalidException();

        row.ConsumedAt = now;
        await TenantContext.SaveChangesAsync();

        var (accessToken, expiresAtUtc) = candidateTokenService.CreateToken(tenantId, slug, row.EmailNormalized);

        return new CandidateSessionModel
        {
            AccessToken = accessToken,
            ExpiresAtUtc = expiresAtUtc,
            TenantSlug = slug,
        };
    }

    public async Task<List<DemoCandidateLinkModel>> GetDemoLinks()
    {
        if (!bool.TryParse(configuration[DemoLinksEnabledConfigKey], out var enabled) || !enabled)
            throw new DemoCandidateLinksDisabledException();

        var tenantId = UserContextService.TenantId;
        if (tenantId == Guid.Empty)
            return [];

        var slug = await adminContext.Tenant.AsNoTracking()
            .Where(x => x.Id == tenantId)
            .Select(x => x.Slug)
            .FirstOrDefaultAsync();
        if (string.IsNullOrEmpty(slug))
            return [];

        // The picking is shared with the mobile app's demo accounts.
        var picked = await DemoCandidatePicker.Pick(TenantContext, MaxDemoLinks);

        var now = DateTime.UtcNow;
        var result = new List<DemoCandidateLinkModel>();
        foreach (var option in picked)
        {
            // Same lazy cleanup as CandidateLinkSender, for this email only. No throttle here.
            var expired = await TenantContext.CandidateLoginToken
                .Where(x => x.EmailNormalized == option.Email && x.ExpiresAt <= now)
                .ToListAsync();
            if (expired.Count > 0)
                TenantContext.CandidateLoginToken.RemoveRange(expired);

            var token = OpaqueTokenGenerator.Generate();
            var expiresAt = now + DemoLinkLifetime;
            TenantContext.CandidateLoginToken.Add(new TenantEntity.CandidateLoginToken
            {
                EmailNormalized = option.Email,
                TokenHash = CandidateLoginTokenHasher.Hash(token),
                CreatedAt = now,
                ExpiresAt = expiresAt,
            });

            result.Add(new DemoCandidateLinkModel
            {
                Name = option.Name,
                Email = option.Email,
                Summary = option.Summary,
                Token = token,
                ExpiresAtUtc = expiresAt,
                TenantSlug = slug,
            });
        }

        if (result.Count > 0)
            await TenantContext.SaveChangesAsync();

        return result;
    }
}
