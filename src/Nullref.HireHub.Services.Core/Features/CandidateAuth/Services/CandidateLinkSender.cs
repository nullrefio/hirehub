using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;

public interface ICandidateLinkSender
{
    /// <summary>Creates and emails a sign-in link if <paramref name="emailNormalized"/> belongs to a
    /// Candidate of the ambient tenant and the throttle allows it; otherwise does nothing at all,
    /// silently. Runs in the background scope, never on the request path. A <see cref="CandidateLoginChannelConstants.Mobile"/>
    /// request also gets a 6-digit code in the email (MOBILE-APP-PLAN.md section 3.3).</summary>
    Task Send(string emailNormalized, string? requestIp, CandidateLoginChannelConstants channel = CandidateLoginChannelConstants.Web);
}

/// <summary>
/// The work behind request-link (CANDIDATE-HUB-PLAN.md §2.2), run by the background worker in a
/// per-item scope whose IUserContextService.TenantId is already set to the request's tenant.
/// Every "nothing to do" outcome (no matching Candidate, throttled, no PublicSiteBaseUrl) returns
/// without a trace visible to the requester — the HTTP response was sent long before this runs.
///
/// Throttle: at most <see cref="MaxLinksPerWindow"/> links per email per <see cref="Window"/>,
/// counted from CandidateLoginToken itself. Because a link lives exactly as long as the window,
/// the lazy cleanup of expired rows never removes a row that still counts.
/// </summary>
[ScopedLifetime]
public class CandidateLinkSender(
    IServiceConfiguration serviceConfiguration,
    AdminDataContextType adminContext,
    IEmailSender emailSender,
    IConfiguration configuration)
    : ServiceBase(serviceConfiguration), ICandidateLinkSender
{
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    public const int MaxLinksPerWindow = 3;

    public async Task Send(string emailNormalized, string? requestIp, CandidateLoginChannelConstants channel = CandidateLoginChannelConstants.Web)
    {
        var now = DateTime.UtcNow;

        // Lazy cleanup for this email only: expired rows (consumed rows expire on the same clock,
        // so they go too) — no separate purge job needed.
        var expired = await TenantContext.CandidateLoginToken
            .Where(x => x.EmailNormalized == emailNormalized && x.ExpiresAt <= now)
            .ToListAsync();
        if (expired.Count > 0)
        {
            TenantContext.CandidateLoginToken.RemoveRange(expired);
            await TenantContext.SaveChangesAsync();
        }

        var hasCandidate = await TenantContext.Candidate.AsNoTracking()
            .AnyAsync(x => x.Email != null && x.Email.ToLower() == emailNormalized);
        if (!hasCandidate)
            return;

        var windowStart = now - Window;
        var recentLinks = await TenantContext.CandidateLoginToken.AsNoTracking()
            .CountAsync(x => x.EmailNormalized == emailNormalized && x.CreatedAt > windowStart);
        if (recentLinks >= MaxLinksPerWindow)
        {
            _logger.LogInformation("Candidate sign-in link throttled for tenant {TenantId}.", UserContextService.TenantId);
            return;
        }

        var baseUrl = configuration["PublicSiteBaseUrl"]?.Trim().TrimEnd('/') ?? string.Empty;
        if (baseUrl.Length == 0)
        {
            _logger.LogWarning("Candidate sign-in link not sent for tenant {TenantId}: PublicSiteBaseUrl is not configured.", UserContextService.TenantId);
            return;
        }

        var slug = await adminContext.Tenant.AsNoTracking()
            .Where(x => x.Id == UserContextService.TenantId)
            .Select(x => x.Slug)
            .FirstOrDefaultAsync();
        if (string.IsNullOrEmpty(slug))
        {
            _logger.LogWarning("Candidate sign-in link not sent: tenant {TenantId} has no slug.", UserContextService.TenantId);
            return;
        }

        var companyName = await TenantContext.Company.AsNoTracking().Select(x => x.Name).FirstOrDefaultAsync();

        var token = OpaqueTokenGenerator.Generate();
        var row = new TenantEntity.CandidateLoginToken
        {
            EmailNormalized = emailNormalized,
            TokenHash = CandidateLoginTokenHasher.Hash(token),
            CreatedAt = now,
            ExpiresAt = now + LinkLifetime,
            RequestIp = requestIp is { Length: > TenantEntity.CandidateLoginToken.MaxLengthValues.RequestIp }
                ? requestIp[..TenantEntity.CandidateLoginToken.MaxLengthValues.RequestIp]
                : requestIp,
            Channel = channel,
        };

        string? code = null;
        if (channel == CandidateLoginChannelConstants.Mobile)
        {
            code = CandidateLoginCode.Generate();
            row.CodeHash = CandidateLoginCode.Hash(row.Id, code);
        }

        TenantContext.CandidateLoginToken.Add(row);
        await TenantContext.SaveChangesAsync();

        // The token rides in the URL fragment so it never reaches server logs or Referer headers;
        // the page reads it client side and only POSTs it once the candidate clicks Continue.
        var link = $"{baseUrl}/careers/{slug}/my/verify#token={token}";
        var company = string.IsNullOrWhiteSpace(companyName) ? "the careers site" : companyName;

        if (code == null)
        {
            await emailSender.Send(
                emailNormalized,
                $"Your sign-in link for {company}",
                $"""
                Hello,

                Use the link below to see your applications at {company}:

                {link}

                This link expires in {(int)LinkLifetime.TotalMinutes} minutes and can be used once. If you did not request it, you can safely ignore this email.
                """);
            return;
        }

        // The app's email: the same link (it opens the app when it is installed, the website otherwise) and the code for signing in on a phone
        // while reading the email on another device. Link and code are the same single-use sign-in: using either one spends both.
        await emailSender.Send(
            emailNormalized,
            $"Your sign-in code for {company}",
            $"""
            Hello,

            Your sign-in code for {company} is:

            {code}

            Enter it in the HireHub app. Or, on the phone you are signing in on, open this link:

            {link}

            The code and the link expire in {(int)LinkLifetime.TotalMinutes} minutes and can be used once. If you did not request them, you can safely ignore this email.
            """);
    }
}
