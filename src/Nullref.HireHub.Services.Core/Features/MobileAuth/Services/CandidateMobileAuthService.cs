using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Models;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.MobileAuth.Services;

public interface ICandidateMobileAuthService
{
    /// <summary>Agency search for the app's first sign-in step: tenants whose name contains <paramref name="q"/> (at least 2 characters, otherwise nothing is
    /// returned, so the list cannot be scraped with an empty query), at most <see cref="CandidateMobileAuthService.MaxAgencies"/>, by name.</summary>
    [QueryMethod]
    Task<ListItemsModel<AgencyModel>> SearchAgencies(string? q);

    /// <summary>Validates the request and queues the real work (lookup, token and code write, email) for the background worker, exactly like the web
    /// request-link, but for the mobile channel: the email carries the link and a 6-digit code. Never reveals whether the agency or the email matched.</summary>
    [CommandMethod]
    Task RequestLink(CandidateMobileRequestLinkModel model);

    /// <summary>Exchanges the emailed link token for a candidate session (tokens plus refresh token). Throws <see cref="CandidateLinkInvalidException"/> for every failure.</summary>
    [CommandMethod]
    Task<CandidateLoginResponseModel> Verify(CandidateMobileVerifyModel model);

    /// <summary>Exchanges the emailed 6-digit code for a candidate session. A wrong code counts against every live code of the email (5 wrong attempts burn
    /// the row); a right one is single use. Throws <see cref="CandidateLinkInvalidException"/> for every failure. Also the review-demo path.</summary>
    [CommandMethod]
    Task<CandidateLoginResponseModel> VerifyCode(CandidateMobileVerifyCodeModel model);

    /// <summary>DEMO ONLY: up to <see cref="CandidateMobileAuthService.MaxDemoAccounts"/> sample candidates of the agency for the app's account picker (name and a
    /// headline, never an email). Throws <see cref="DemoAccountsUnavailableException"/> unless <c>DemoSite:CandidateLinksEnabled</c> is true and the agency exists.</summary>
    [QueryMethod]
    Task<ListItemsModel<DemoCandidateAccountModel>> GetDemoAccounts(string tenantSlug);

    /// <summary>DEMO ONLY: signs the sample candidate named by the key in without an email or a code, through the same session path as <see cref="VerifyCode"/>.
    /// Throws <see cref="DemoAccountsUnavailableException"/> when the switch is off, the agency is unknown or the key names no candidate of it.</summary>
    [CommandMethod]
    Task<CandidateLoginResponseModel> DemoLogin(CandidateMobileDemoLoginModel model);
}

/// <summary>The demo accounts are switched off (the default), or the agency or the candidate is unknown. CandidateAuthController maps it to a bare 404, so
/// production exposes nothing and nothing says which check failed.</summary>
public sealed class DemoAccountsUnavailableException() : Exception("Demo candidate accounts are not available.");

/// <summary>
/// The anonymous candidate half of mobile sign-in (MOBILE-APP-PLAN.md section 3.3). Like <see cref="MobileAuthService"/> it runs before any tenant is
/// known (the tenant comes from the slug in the body) and opens the tenant context itself. The tokens, the throttle (3 per 15 minutes per tenant and
/// email) and the lazy cleanup are the web flow's: <see cref="CandidateLinkSender"/> writes the CandidateLoginToken and the email, this service redeems them.
/// </summary>
[ScopedLifetime]
public class CandidateMobileAuthService : AdminServiceBase, ICandidateMobileAuthService
{
    public const int MaxAgencies = 10;
    public const int MinAgencyQueryLength = 2;
    public const int MaxDemoAccounts = 6;

    /// <summary>The demo tenant that may use the review code (DemoSite:CandidateReviewTenantSlug).</summary>
    public const string ReviewTenantSlugConfigKey = "DemoSite:CandidateReviewTenantSlug";
    public const string ReviewEmailConfigKey = "DemoSite:CandidateReviewEmail";
    public const string ReviewCodeConfigKey = "DemoSite:CandidateReviewCode";

    private readonly ICandidateLinkDispatcher _dispatcher;
    private readonly ICandidateTokenService _candidateTokenService;
    private readonly IUserContextService _userContext;
    private readonly IConfiguration _configuration;
    private readonly Func<Guid, DbContextOptions<TenantDataContextType>> _tenantOptionsFactory;

    public CandidateMobileAuthService(
        ILoggerFactory loggerFactory,
        AdminDataContextType adminContext,
        ICandidateLinkDispatcher dispatcher,
        ICandidateTokenService candidateTokenService,
        IUserContextService userContext,
        IConfiguration configuration,
        Func<Guid, DbContextOptions<TenantDataContextType>> tenantOptionsFactory)
        : base(loggerFactory, adminContext)
    {
        _dispatcher = dispatcher;
        _candidateTokenService = candidateTokenService;
        _userContext = userContext;
        _configuration = configuration;
        _tenantOptionsFactory = tenantOptionsFactory;
    }

    public async Task<ListItemsModel<AgencyModel>> SearchAgencies(string? q)
    {
        var term = q?.Trim().ToLowerInvariant() ?? string.Empty;
        if (term.Length < MinAgencyQueryLength)
            return new ListItemsModel<AgencyModel> { Items = [] };

        var tenants = await AdminContext.Tenant.AsNoTracking()
            .Where(x => x.IsCreated && !x.HasCreationError && x.Name.ToLower().Contains(term))
            .OrderBy(x => x.Name)
            .Take(MaxAgencies)
            .Select(x => new { x.Id, x.Name, x.Slug })
            .ToListAsync();

        var items = new List<AgencyModel>();
        foreach (var tenant in tenants)
        {
            // The logo lives in the tenant's own schema (Company.LogoUrl), so each hit is read from its context (at most MaxAgencies of them).
            string? logoUrl = null;
            try
            {
                await using var context = TenantDataContextType.Create(_tenantOptionsFactory(tenant.Id), tenant.Id);
                logoUrl = await context.Company.AsNoTracking().Select(x => x.LogoUrl).FirstOrDefaultAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "The logo of tenant {TenantId} could not be read for the agency search.", tenant.Id);
            }

            items.Add(new AgencyModel { Name = tenant.Name, Slug = tenant.Slug, LogoUrl = string.IsNullOrWhiteSpace(logoUrl) ? null : logoUrl });
        }

        return new ListItemsModel<AgencyModel> { Items = items };
    }

    public async Task RequestLink(CandidateMobileRequestLinkModel model)
    {
        model.Validate();

        var slug = model.TenantSlug.Trim().ToLowerInvariant();
        var tenantId = await AdminContext.Tenant.AsNoTracking()
            .Where(x => x.Slug == slug && x.IsCreated)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync();

        // An unknown agency is answered like a known one with an unknown email: the caller gets the same 202 and nothing else.
        if (tenantId is not { } resolvedTenantId)
            return;

        var accepted = _dispatcher.TryEnqueue(new CandidateLinkRequest(
            resolvedTenantId,
            model.Email.Trim().ToLowerInvariant(),
            _userContext.IpAddress,
            CandidateLoginChannelConstants.Mobile));

        if (!accepted)
            _logger.LogWarning("Candidate sign-in link queue is full; dropped a mobile request for tenant {TenantId}.", resolvedTenantId);
    }

    public async Task<CandidateLoginResponseModel> Verify(CandidateMobileVerifyModel model)
    {
        model.Validate();

        var tenant = await ResolveTenant(model.TenantSlug) ?? throw new CandidateLinkInvalidException();
        await using var context = TenantDataContextType.Create(_tenantOptionsFactory(tenant.Id), tenant.Id);

        var now = DateTime.UtcNow;
        var hash = CandidateLoginTokenHasher.Hash(model.Token.Trim());
        var row = await context.CandidateLoginToken.FirstOrDefaultAsync(x => x.TokenHash == hash && x.ConsumedAt == null && x.ExpiresAt > now)
            ?? throw new CandidateLinkInvalidException();

        row.ConsumedAt = now;
        await context.SaveChangesAsync();

        return await SignIn(context, tenant, row.EmailNormalized, model.Device, now);
    }

    public async Task<CandidateLoginResponseModel> VerifyCode(CandidateMobileVerifyCodeModel model)
    {
        model.Validate();

        var tenant = await ResolveTenant(model.TenantSlug) ?? throw new CandidateLinkInvalidException();
        var email = model.Email.Trim().ToLowerInvariant();
        var code = model.Code.Trim();
        if (!CandidateLoginCode.IsWellFormed(code))
            throw new CandidateLinkInvalidException();

        await using var context = TenantDataContextType.Create(_tenantOptionsFactory(tenant.Id), tenant.Id);
        var now = DateTime.UtcNow;

        if (IsReviewCode(tenant.Slug, email, code))
            return await SignIn(context, tenant, email, model.Device, now);

        // Every live code of this email competes: a person who asked twice may type either email's code. A wrong guess is charged to all of them,
        // so the budget is 5 guesses per 15 minutes in total, however many emails are outstanding (each guess is checked against at most 3 codes).
        var live = await context.CandidateLoginToken
            .Where(x => x.EmailNormalized == email && x.CodeHash != null && x.ConsumedAt == null && x.ExpiresAt > now
                && x.FailedAttempts < TenantEntity.CandidateLoginToken.MaxFailedAttempts)
            .ToListAsync();

        var match = live.FirstOrDefault(x => CandidateLoginCode.Matches(x.Id, code, x.CodeHash));
        if (match == null)
        {
            foreach (var row in live)
            {
                row.FailedAttempts++;
                if (row.FailedAttempts >= TenantEntity.CandidateLoginToken.MaxFailedAttempts)
                    row.ConsumedAt = now;   // burned: neither the code nor the link of this email works any more
            }

            if (live.Count > 0)
                await context.SaveChangesAsync();

            throw new CandidateLinkInvalidException();
        }

        match.ConsumedAt = now;
        await context.SaveChangesAsync();

        return await SignIn(context, tenant, email, model.Device, now);
    }

    public async Task<ListItemsModel<DemoCandidateAccountModel>> GetDemoAccounts(string tenantSlug)
    {
        var tenant = await ResolveDemoTenant(tenantSlug);
        await using var context = TenantDataContextType.Create(_tenantOptionsFactory(tenant.Id), tenant.Id);

        var picked = await DemoCandidatePicker.Pick(context, MaxDemoAccounts);
        return new ListItemsModel<DemoCandidateAccountModel>
        {
            Items = picked.Select(x => new DemoCandidateAccountModel
            {
                Key = x.CandidateId.ToString("N"),
                DisplayName = x.Name,
                Headline = string.IsNullOrWhiteSpace(x.Summary) ? null : x.Summary,
            }).ToList(),
        };
    }

    public async Task<CandidateLoginResponseModel> DemoLogin(CandidateMobileDemoLoginModel model)
    {
        if (!IsDemoEnabled())
            throw new DemoAccountsUnavailableException();

        model.Validate();

        var tenant = await ResolveDemoTenant(model.TenantSlug);
        if (!Guid.TryParse(model.Key.Trim(), out var candidateId))
            throw new DemoAccountsUnavailableException();

        await using var context = TenantDataContextType.Create(_tenantOptionsFactory(tenant.Id), tenant.Id);
        var email = await context.Candidate.AsNoTracking()
            .Where(x => x.Id == candidateId && x.Email != null && x.Email != string.Empty)
            .Select(x => x.Email)
            .FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(email))
            throw new DemoAccountsUnavailableException();

        return await SignIn(context, tenant, email.Trim().ToLowerInvariant(), model.Device, DateTime.UtcNow);
    }

    private bool IsDemoEnabled()
        => bool.TryParse(_configuration[CandidateAuthService.DemoLinksEnabledConfigKey], out var enabled) && enabled;

    private async Task<(Guid Id, string Slug, string Name)> ResolveDemoTenant(string? slug)
    {
        if (!IsDemoEnabled() || string.IsNullOrWhiteSpace(slug))
            throw new DemoAccountsUnavailableException();

        return await ResolveTenant(slug) ?? throw new DemoAccountsUnavailableException();
    }

    /// <summary>The app-store review path (MOBILE-APP-PLAN.md section 8): reviewers cannot read email, so on the DEMO tenant, while
    /// <c>DemoSite:CandidateLinksEnabled</c> is on, one fixed review address accepts one configured code. Needs all four settings and the tenant slug to match,
    /// so no other tenant and no other address can ever use it; with the switch off (the default) the configured code is inert.</summary>
    private bool IsReviewCode(string tenantSlug, string email, string code)
    {
        if (!IsDemoEnabled())
            return false;

        var reviewSlug = _configuration[ReviewTenantSlugConfigKey]?.Trim().ToLowerInvariant();
        var reviewEmail = _configuration[ReviewEmailConfigKey]?.Trim().ToLowerInvariant();
        var reviewCode = _configuration[ReviewCodeConfigKey]?.Trim();
        if (string.IsNullOrEmpty(reviewSlug) || string.IsNullOrEmpty(reviewEmail) || !CandidateLoginCode.IsWellFormed(reviewCode))
            return false;

        return reviewSlug == tenantSlug
            && reviewEmail == email
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(reviewCode!), Encoding.ASCII.GetBytes(code));
    }

    private async Task<(Guid Id, string Slug, string Name)?> ResolveTenant(string slug)
    {
        var normalized = slug.Trim().ToLowerInvariant();
        var tenant = await AdminContext.Tenant.AsNoTracking()
            .Where(x => x.Slug == normalized && x.IsCreated)
            .Select(x => new { x.Id, x.Slug, x.Name })
            .FirstOrDefaultAsync();
        return tenant == null ? null : (tenant.Id, tenant.Slug, tenant.Name);
    }

    private async Task<CandidateLoginResponseModel> SignIn(
        TenantDataContextType context, (Guid Id, string Slug, string Name) tenant, string email, MobileDeviceInfoModel device, DateTime now)
    {
        var partyId = await MobileSessionEngine.GetOrCreateCandidatePartyId(context, email);
        var issued = await MobileSessionEngine.Issue(context, partyId, MobileSessionKindConstants.Candidate, tenant.Slug, device, MobileSessionSettings.RefreshTokenLifetime(_configuration), now);

        return CreateResponse(tenant.Id, tenant.Slug, tenant.Name, email, issued);
    }

    internal CandidateLoginResponseModel CreateResponse(Guid tenantId, string slug, string tenantName, string email, IssuedSession issued)
    {
        var (accessToken, accessExpiresAtUtc) = _candidateTokenService.CreateToken(
            tenantId, slug, email, [new Claim(MobileClaimTypes.SessionId, issued.Session.Id.ToString())]);

        return new CandidateLoginResponseModel
        {
            AccessToken = accessToken,
            AccessTokenExpiresAtUtc = accessExpiresAtUtc,
            RefreshToken = issued.RefreshToken,
            RefreshTokenExpiresAtUtc = issued.Session.ExpiresAt,
            TenantSlug = slug,
            TenantName = tenantName,
            Email = email,
        };
    }
}
