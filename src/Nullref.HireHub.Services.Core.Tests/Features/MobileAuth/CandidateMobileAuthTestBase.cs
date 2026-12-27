using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Models;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Email.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.MobileAuth;

/// <summary>Shared arrangement for the candidate mobile sign-in tests (MOBILE-APP-PLAN.md section 3.3): the "acme" tenant of <see cref="MobileAuthTestBase"/>,
/// a fake email sender, the real sender and the real <see cref="CandidateMobileAuthService"/> over the in-memory databases.</summary>
public abstract class CandidateMobileAuthTestBase : MobileAuthTestBase
{
    protected const string BaseUrl = "https://hirehub.example";
    protected const string CandidateEmail = "nurse@example.com";

    protected readonly FakeEmailSender EmailSender = new();
    protected readonly CandidateLinkDispatcher Dispatcher = new();

    protected IConfiguration CandidateConfig(Dictionary<string, string?>? extra = null)
    {
        var values = new Dictionary<string, string?> { ["PublicSiteBaseUrl"] = BaseUrl };
        foreach (var pair in extra ?? [])
            values[pair.Key] = pair.Value;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    protected CandidateLinkSender BuildSender()
        => GetService<CandidateLinkSender>(OpenAdminContext(), EmailSender, CandidateConfig());

    protected CandidateMobileAuthService BuildCandidateAuth(IConfiguration? config = null)
    {
        Func<Guid, DbContextOptions<TenantDataContextType>> factory = _ => TenantOptions;
        return GetAdminService<CandidateMobileAuthService>(Dispatcher, new CandidateTokenService(Settings()), userContext, config ?? CandidateConfig(), factory);
    }

    protected void AddCandidate(string email = CandidateEmail)
    {
        using var context = OpenTenantContext();
        context.Candidate.Add(new TenantEntity.Candidate { FirstName = "Nia", LastName = "Nurse", Email = email });
        context.SaveChanges();
    }

    /// <summary>Runs the sender for the mobile channel and returns what the email carried.</summary>
    protected async Task<(string Code, string Token, Guid RowId)> IssueMobileEmail(string email = CandidateEmail, bool addCandidate = true)
    {
        if (addCandidate)
            AddCandidate(email);

        var before = EmailSender.Sent.Count;
        await BuildSender().Send(email, "203.0.113.9", CandidateLoginChannelConstants.Mobile);
        Assert.Equal(before + 1, EmailSender.Sent.Count);

        var body = EmailSender.Sent.Last().Body;
        var code = Regex.Match(body, @"^(\d{6})\r?$", RegexOptions.Multiline).Groups[1].Value;
        var tokenStart = body.IndexOf("#token=", StringComparison.Ordinal) + "#token=".Length;
        var tokenEnd = body.IndexOfAny(['\r', '\n', ' '], tokenStart);
        var token = body[tokenStart..(tokenEnd < 0 ? body.Length : tokenEnd)];

        using var context = OpenTenantContext();
        var row = context.CandidateLoginToken.AsNoTracking().Single(x => x.TokenHash == CandidateLoginTokenHasher.Hash(token));
        return (code, token, row.Id);
    }

    protected List<TenantEntity.CandidateLoginToken> Tokens()
    {
        using var context = OpenTenantContext();
        return context.CandidateLoginToken.AsNoTracking().OrderBy(x => x.CreatedAt).ToList();
    }

    protected static CandidateMobileVerifyCodeModel CodeBody(string code, string email = CandidateEmail, string slug = Slug, string deviceId = "phone-1")
        => new() { TenantSlug = slug, Email = email, Code = code, Device = Device(deviceId) };

    protected static CandidateMobileVerifyModel LinkBody(string token, string slug = Slug, string deviceId = "phone-1")
        => new() { TenantSlug = slug, Token = token, Device = Device(deviceId) };

    /// <summary>Another code of the same length that is not <paramref name="code"/>.</summary>
    protected static string WrongCode(string code) => code == "000000" ? "000001" : "000000";
}
