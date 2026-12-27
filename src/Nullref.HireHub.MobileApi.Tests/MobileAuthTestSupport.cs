using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.DataStorage.Domain.Types;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntity = Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>
/// Base of the endpoint tests that sign in: every test gets its OWN host (a new factory per test class instance, which xunit creates per test), so the
/// in-memory databases, the per-IP rate-limit counters and the per-email lockout never leak from one test into the next. Seeds one tenant ("acme")
/// with one active recruiter.
/// </summary>
public abstract class MobileAuthEndpointTestBase : IDisposable
{
    protected const string Slug = "acme";
    protected const string Email = "jane@acme.test";
    protected const string Password = "correct-horse-9";

    protected readonly MobileApiFactory Factory = new();
    protected readonly HttpClient Client;
    protected Guid UserId { get; private set; }

    protected MobileAuthEndpointTestBase()
    {
        Client = Factory.CreateClient();
        Seed();
    }

    public void Dispose()
    {
        Client.Dispose();
        Factory.Dispose();
        GC.SuppressFinalize(this);
    }

    private void Seed()
    {
        using var scope = Factory.Services.CreateScope();
        var admin = scope.ServiceProvider.GetRequiredService<AdminDataContextType>();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();

        admin.Tenant.Add(new AdminEntity.Tenant(Factory.TenantId) { Name = "Acme Staffing", Slug = Slug, IsCreated = true });
        var role = new TenantEntity.Role { Name = "Recruiter", Permissions = [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard], IsEditable = true };
        tenant.Role.Add(role);
        var user = TenantUserProvisioning.CreateUser(tenant, admin, Factory.TenantId, Email, "Jane", "Doe", Password, [role.Id]);
        tenant.SaveChanges();
        admin.SaveChanges();
        UserId = user.UserId;
    }

    protected static object DeviceBody(string deviceId = "device-1") => new { deviceId, platform = "Ios", appVersion = "1.0.0", deviceName = "Jane's iPhone" };

    protected Task<HttpResponseMessage> PostLogin(string email = Email, string password = Password, string deviceId = "device-1")
        => Client.PostAsJsonAsync("api/v1/auth/staff/login", new { email, password, device = DeviceBody(deviceId) });

    protected Task<HttpResponseMessage> PostRefresh(string refreshToken)
        => Client.PostAsJsonAsync("api/v1/auth/refresh", new { refreshToken });

    protected async Task<SignedIn> SignIn(string deviceId = "device-1")
    {
        var response = await PostLogin(deviceId: deviceId);
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        return await ReadTokens(response);
    }

    protected static async Task<SignedIn> ReadTokens(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        return new SignedIn(root.GetProperty("accessToken").GetString()!, root.GetProperty("refreshToken").GetString()!);
    }

    protected Task<HttpResponseMessage> Send(HttpMethod method, string url, string? accessToken, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (accessToken != null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (body != null)
            request.Content = JsonContent.Create(body);
        return Client.SendAsync(request);
    }

    /// <summary>A candidate session JWT the way the candidate hub issues it (own audience and signing key), for the cross-side checks.</summary>
    protected string CandidateToken(string email = "candidate@example.com")
    {
        var settings = new JwtSettings
        {
            Issuer = "hirehub",
            Audience = "hirehub-clients",
            SigningKey = JwtValidationParametersFactory.DevelopmentStaffSigningKey,
            CandidateAudience = "hirehub-candidate",
            CandidateSigningKey = JwtValidationParametersFactory.DevelopmentCandidateSigningKey,
        };
        return new CandidateTokenService(settings).CreateToken(Factory.TenantId, Slug, email).AccessToken;
    }

    /// <summary>A staff token the way the website login issues it (30 days, no session claim).</summary>
    protected string WebStaffToken()
    {
        var settings = new JwtSettings { Issuer = "hirehub", Audience = "hirehub-clients", SigningKey = JwtValidationParametersFactory.DevelopmentStaffSigningKey, ExpirationDays = 30 };
        return new TokenService(settings).CreateToken(UserId, Email).AccessToken;
    }

    protected void SetUserActive(bool active)
    {
        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
        tenant.UserAccount.Single(x => x.UserId == UserId).IsActive = active;
        tenant.SaveChanges();
    }

    protected sealed record SignedIn(string AccessToken, string RefreshToken);
}
