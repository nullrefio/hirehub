using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.DataStorage.Domain.Types;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>
/// Badge scan at events (M18): "My QR" is for candidates only (401 for no token or a staff token) and is idempotent; the recruiter's scan needs ViewCandidates (401 / 403), resolves the opaque code to the candidate of the
/// agency (or only to the email for somebody who is not a candidate yet), answers 404 for an unknown, malformed or other agency's code, and both calls are rate limited per address.
/// </summary>
public class CandidateQrEndpointTests : MobileAuthEndpointTestBase
{
    private const string AdaEmail = "ada@example.com";
    private const string NoViewEmail = "nora@acme.test";
    private const string QrUrl = "api/v1/candidate/qr";
    private const string ScanUrl = "api/v1/recruiter/candidates/scan";

    private Guid _adaCandidateId;

    public CandidateQrEndpointTests()
    {
        using var scope = Factory.Services.CreateScope();
        var admin = scope.ServiceProvider.GetRequiredService<AdminDataContextType>();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();

        var none = new TenantEntity.Role { Name = "Nothing", IsEditable = true, Permissions = [PermissionConstants.ViewKanbanBoard] };
        tenant.Role.Add(none);
        TenantUserProvisioning.CreateUser(tenant, admin, Factory.TenantId, NoViewEmail, "Nora", "Nope", Password, [none.Id]);
        var ada = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = "Ada@Example.com" };
        tenant.Candidate.Add(ada);
        tenant.SaveChanges();
        admin.SaveChanges();
        _adaCandidateId = ada.Id;
    }

    private static async Task<JsonDocument> Json(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"Expected {expected} but got {response.StatusCode}: {text}");
        return JsonDocument.Parse(text);
    }

    private async Task<string> MyCode(string email = AdaEmail)
    {
        using var json = await Json(await Send(HttpMethod.Post, QrUrl, CandidateToken(email)), HttpStatusCode.Created);
        return json.RootElement.GetProperty("code").GetString()!;
    }

    // ---------- authentication and permission ----------

    [Fact]
    public async Task MyQr_WithoutAToken_OrWithAStaffToken_Is401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, QrUrl, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, QrUrl, (await SignIn()).AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, QrUrl, WebStaffToken())).StatusCode);
    }

    [Fact]
    public async Task Scan_WithoutAToken_OrWithACandidateToken_Is401()
    {
        var code = await MyCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, ScanUrl, null, new { code })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, ScanUrl, CandidateToken(AdaEmail), new { code })).StatusCode);
    }

    [Fact]
    public async Task Scan_WithoutViewCandidates_Is403_EvenForAValidCode()
    {
        var code = await MyCode();
        var login = await PostLogin(NoViewEmail);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, ScanUrl, (await ReadTokens(login)).AccessToken, new { code })).StatusCode);
    }

    // ---------- my code ----------

    [Fact]
    public async Task MyQr_ReturnsAnOpaqueCodeWithItsExpiry_AndTheSameOneAgain()
    {
        using var first = await Json(await Send(HttpMethod.Post, QrUrl, CandidateToken(AdaEmail)), HttpStatusCode.Created);
        using var second = await Json(await Send(HttpMethod.Post, QrUrl, CandidateToken(AdaEmail)), HttpStatusCode.Created);

        var code = first.RootElement.GetProperty("code").GetString()!;
        Assert.Matches("^[A-Z2-7]{12}$", code);
        Assert.Equal(code, second.RootElement.GetProperty("code").GetString());
        Assert.InRange(first.RootElement.GetProperty("expiresAt").GetDateTime(), DateTime.UtcNow.AddHours(23), DateTime.UtcNow.AddHours(25));
        Assert.Equal(2, first.RootElement.EnumerateObject().Count());   // the code and its expiry: nothing about the person
        Assert.NotEqual(code, await MyCode("bea@example.com"));
    }

    // ---------- scan ----------

    [Fact]
    public async Task Scan_ResolvesTheCodeToTheCandidateOfTheAgency()
    {
        var code = await MyCode();

        using var json = await Json(await Send(HttpMethod.Post, ScanUrl, (await SignIn()).AccessToken, new { code }));

        Assert.Equal(_adaCandidateId, json.RootElement.GetProperty("candidateId").GetGuid());
        Assert.Equal("Ada Lovelace", json.RootElement.GetProperty("fullName").GetString());
        Assert.Equal(AdaEmail, json.RootElement.GetProperty("email").GetString());
    }

    [Fact]
    public async Task Scan_ForSomebodyWhoIsNotACandidateYet_ReturnsOnlyTheEmail()
    {
        var code = await MyCode("newcomer@example.com");

        using var json = await Json(await Send(HttpMethod.Post, ScanUrl, (await SignIn()).AccessToken, new { code }));

        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("candidateId").ValueKind);
        Assert.Equal("newcomer@example.com", json.RootElement.GetProperty("email").GetString());
    }

    [Fact]
    public async Task Scan_AnUnknownOrMalformedCode_Is404_AndAnEmptyOneIsA400()
    {
        var jane = (await SignIn()).AccessToken;

        foreach (var code in new[] { "ABCDEFGHJKLM", "nope", "!!!!-!!!!-!!!!" })
            Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, ScanUrl, jane, new { code })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, ScanUrl, jane, new { code = "" })).StatusCode);
    }

    [Fact]
    public async Task Scan_AnExpiredCode_Is404()
    {
        var code = await MyCode();
        using (var scope = Factory.Services.CreateScope())
        {
            var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
            tenant.CandidateQrCode.Single(x => x.Code == code).ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
            tenant.SaveChanges();
        }

        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, ScanUrl, (await SignIn()).AccessToken, new { code })).StatusCode);
    }

    [Fact]
    public async Task Scan_ACodeOfAnotherAgency_Is404()
    {
        using var other = new OtherAgency();
        var code = await other.MyCode();

        // The same code is valid in its own agency and unknown in this one.
        Assert.Equal(HttpStatusCode.OK, (await other.Scan(code)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, ScanUrl, (await SignIn()).AccessToken, new { code })).StatusCode);
    }

    // ---------- rate limits ----------

    [Fact]
    public async Task Scan_IsLimitedTo60APerMinutePerAddress()
    {
        var jane = (await SignIn()).AccessToken;
        HttpStatusCode last = default;
        for (var i = 0; i < 61; i++)
            last = (await Send(HttpMethod.Post, ScanUrl, jane, new { code = "ABCDEFGHJKLM" })).StatusCode;

        Assert.Equal(HttpStatusCode.TooManyRequests, last);
    }

    [Fact]
    public async Task MyQr_IsLimitedTo20APerMinutePerAddress()
    {
        var token = CandidateToken(AdaEmail);
        HttpStatusCode last = default;
        for (var i = 0; i < 21; i++)
            last = (await Send(HttpMethod.Post, QrUrl, token)).StatusCode;

        Assert.Equal(HttpStatusCode.TooManyRequests, last);
    }

    /// <summary>A second host with its own agency (its own tenant id and database), to prove a code does not cross agencies.</summary>
    private sealed class OtherAgency : MobileAuthEndpointTestBase
    {
        public async Task<string> MyCode()
        {
            using var json = JsonDocument.Parse(await (await Send(HttpMethod.Post, QrUrl, CandidateToken("zed@example.com"))).Content.ReadAsStringAsync());
            return json.RootElement.GetProperty("code").GetString()!;
        }

        public async Task<HttpResponseMessage> Scan(string code) => await Send(HttpMethod.Post, ScanUrl, (await SignIn()).AccessToken, new { code });
    }
}
