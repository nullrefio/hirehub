using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;
using Nullref.HireHub.Hosting.Middleware;
using Nullref.HireHub.RestApi.Middleware;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests;

/// <summary>
/// This project's own fake-authentication scheme.
///
/// DELIBERATELY NOT <c>Nullref.Common.Testing.MockAuthenticationHandler</c>, even though that
/// type ships in the pinned Nullref.Common.Testing package (confirmed present via `strings`/the
/// package's XML doc comments against the pinned 2026.906.1725 build — MockAuthenticationHandler,
/// FakeAuthenticationSchemeOptions.TenantId, MockUserPermissionHeader, MockEmail, AzureUserId all
/// exist, a 1:1 mirror of the reference project's Reference.Common.Testing.MockAuthenticationHandler). That
/// handler's claim shape (an Azure-AD-style identity: a fixed MockEmail/AzureUserId, TenantId set
/// once on the scheme options) fits the reference project's Azure-federated multi-tenant model, where the
/// controller-under-test's own IMediator is mocked anyway so nothing downstream ever resolves a
/// real permission from a real user row.
///
/// HireHub's federation and authorization are both fundamentally different and BOTH real here
/// (RestApi.Tests has no IMediator to mock — see CustomWebApplicationFactory's own doc comment):
///   - UserFederationMiddleware/TenantIdContextMiddleware resolve TenantId from an Email claim
///     looked up against AdminDataContext.UserMapping, then a "hirehub_tenant_id" claim.
///   - CheckPermissionFilter (Attributes/HasPermissionAttribute.cs) resolves the caller's
///     permissions by calling the REAL IUserAccountService.GetEffectivePermissions(userId) —
///     a live query against TenantDataContext.UserAccount/Role — not from a claim at all.
/// There is no way to "just set a TenantId scheme option" and get an equivalent result, so this
/// hand-ports the mechanics instead, exactly as the scaffold brief's Step 2 sanctions as the
/// fallback when the pre-built package doesn't cover something.
///
/// Mechanism, end to end:
///   1. A test calls <c>.WithPermission(PermissionConstants.X, ...)</c> on the outgoing
///      HttpRequestMessage (zero args = "authenticated, but with no permissions at all" — useful
///      for proving a 403 rather than a 401). This adds the MockUserPermissionHeader header
///      (comma-joined permission names). Reuses that constant NAME for ecosystem consistency
///      with Nullref.Common.Testing's own MockUserPermissionHeader — but this is OUR OWN
///      constant/header, read by OUR OWN TestAuthHandler below, not by
///      Nullref.Common.Testing.MockAuthenticationHandler (that type is never registered in this
///      project's DI at all — see CustomWebApplicationFactory).
///   2. TestAuthHandler.HandleAuthenticateAsync reads that header. If it is absent — including a
///      request built with WithInvalidAuthorizationHeader(), which only sets the ordinary
///      Authorization header this handler never looks at — it returns AuthenticateResult
///      .NoResult(), so [Authorize] correctly 401s the request. This is what every
///      *_Unauthorized test in this project relies on.
///   3. If present, it parses the header into zero or more PermissionConstants and asks
///      TestUserProvisioner for a UserId: a REAL UserAccount row, holding a REAL single-purpose
///      Role granting EXACTLY that permission set, inserted into the same InMemory
///      TenantDataContext CustomWebApplicationFactory already seeded/swapped in — created the
///      first time that exact permission SET is requested and cached (by permission set) after
///      that, for the lifetime of one CustomWebApplicationFactory (i.e. one IClassFixture, i.e.
///      one concrete IT class).
///   4. It builds a ClaimsPrincipal with exactly two claims: ClaimTypes.NameIdentifier (that
///      UserId) and UserFederationMiddleware.TenantIdClaimType ("hirehub_tenant_id", the
///      factory's one fixed TenantId) — deliberately NO Email claim. UserFederationMiddleware
///      still runs (it isn't bypassed), but its own Email→UserMapping lookup short-circuits at
///      its own `string.IsNullOrWhiteSpace(email)` check and returns without touching anything,
///      leaving these two claims as the sole source of truth TenantIdContextMiddleware/
///      UserContextMiddleware read from downstream.
///   5. CheckPermissionFilter then runs for real: it resolves the fabricated user's real
///      effective permissions from the real (InMemory) DB and does a real Any(...Contains) check
///      — so a permission the caller's manufactured Role does NOT contain correctly 403s, exactly
///      like a real caller with the wrong role would.
///
/// UNVERIFIED (no dotnet SDK in this environment — no compiler, no test run): this entire
/// mechanism is reasoned from source reading, not confirmed by actually running a test. See
/// _chunk-notes/rest-api-tests-scaffold.md's "Unverified / needs a compiler" section.
/// </summary>
public static class TestAuthHandlerConstants
{
    public const string SchemeName = "TestScheme";

    /// <summary>Header name kept identical to Nullref.Common.Testing's own
    /// MockUserPermissionHeader constant for ecosystem consistency — but read only by this
    /// project's own TestAuthHandler, never by Nullref.Common.Testing.MockAuthenticationHandler
    /// (not registered in this project's DI).</summary>
    public const string MockUserPermissionHeader = "X-Mock-User-Permission";
}

/// <summary>Adds/removes the fake-auth permission header on an outgoing HttpRequestMessage.
/// Mirrors the reference project's own local `WithPermission` extension
/// (Reference.Services.Core.Tests/HttpClientExtensions.cs) 1:1 in calling convention —
/// that one is ALSO a hand-written local extension there, not part of Reference.Common.Testing,
/// for the exact same reason: the permission header's *meaning* is app-specific.</summary>
public static class HttpRequestMessageTestAuthExtensions
{
    /// <summary>Marks the outgoing request as coming from a real, DB-backed user whose one
    /// single-purpose Role grants exactly these permissions. No arguments means "a real,
    /// authenticated user with zero permissions" — use that (not WithInvalidAuthorizationHeader)
    /// to prove a 403-wrong-permission case, since WithInvalidAuthorizationHeader produces a 401
    /// (no identity at all) instead.</summary>
    public static HttpRequestMessage WithPermission(this HttpRequestMessage requestMessage, params PermissionConstants[] permissions)
    {
        requestMessage.Headers.Remove(TestAuthHandlerConstants.MockUserPermissionHeader);
        requestMessage.Headers.TryAddWithoutValidation(
            TestAuthHandlerConstants.MockUserPermissionHeader,
            permissions.Length == 0 ? "-" : string.Join(",", permissions.Select(x => x.ToString())));
        return requestMessage;
    }
}

public class TestAuthSchemeOptions : AuthenticationSchemeOptions
{
}

/// <summary>
/// Lazily creates, and caches by permission set, a real UserAccount + single-purpose Role in the
/// fixed test tenant's InMemory TenantDataContext. One instance per CustomWebApplicationFactory
/// (registered singleton there), so within one concrete IT class (one factory, one
/// IClassFixture), the same requested permission set always maps to the same UserId — handy if a
/// test wants to assert something about "the current user" across multiple calls.
///
/// Rows are inserted directly via EF (not through IUserAccountService.Create) — deliberately:
/// UserAccountService.Create enforces a password policy and mirrors a UserMapping row into the
/// Admin DB (TenantUserProvisioning.CreateUser), neither of which this fake identity needs (it
/// never authenticates through AuthController.Login, and UserFederationMiddleware's Email-based
/// lookup is deliberately never reached — see this file's class-level doc comment on
/// TestAuthHandler). Mirrors TestBase.SignInAsUserWithPermissions
/// (Nullref.HireHub.Services.Core.Tests/TestBase.cs) in spirit, minus the Admin-DB
/// mirroring that helper does for the exact same reason.
/// </summary>
public class TestUserProvisioner
{
    private readonly DbContextOptions<AdminDataContextType> _adminOptions;
    private readonly DbContextOptions<TenantDataContextType> _tenantOptions;
    private readonly ConcurrentDictionary<string, Guid> _usersByPermissionSet = new();

    public TestUserProvisioner(DbContextOptions<AdminDataContextType> adminOptions, DbContextOptions<TenantDataContextType> tenantOptions, Guid tenantId)
    {
        _adminOptions = adminOptions;
        _tenantOptions = tenantOptions;
        TenantId = tenantId;
    }

    public Guid TenantId { get; }

    public Guid GetOrCreateUserId(IReadOnlyCollection<PermissionConstants> permissions)
    {
        var key = permissions.Count == 0
            ? "(none)"
            : string.Join(",", permissions.Select(x => x.ToString()).OrderBy(x => x, StringComparer.Ordinal));

        return _usersByPermissionSet.GetOrAdd(key, _ => CreateUser(permissions));
    }

    private Guid CreateUser(IReadOnlyCollection<PermissionConstants> permissions)
    {
        var userId = Guid.NewGuid();
        var email = $"{userId}@test.local";

        // Create the user in the tenant context
        using var tenantContext = TenantDataContextType.Create(_tenantOptions, TenantId);

        var role = new Role
        {
            Name = $"test-role-{Guid.NewGuid():N}",
            IsEditable = true,
            Permissions = permissions.ToList(),
        };
        tenantContext.Role.Add(role);

        var user = new UserAccount(userId)
        {
            Email = email,
            FirstName = "Test",
            LastName = "User",
            IsActive = true,
            RoleList = [role.Id],
        };
        tenantContext.UserAccount.Add(user);
        tenantContext.SaveChanges();

        // Create the UserMapping in the admin context so UserFederationMiddleware can find it
        using var adminContext = AdminDataContextType.Create(_adminOptions);
        var userMapping = new UserMapping(userId)
        {
            Email = email,
            TenantId = TenantId,
        };
        adminContext.UserMapping.Add(userMapping);
        adminContext.SaveChanges();

        return userId;
    }
}

/// <summary>The scheme handler itself — see this file's class-level doc comment (on
/// TestAuthHandlerConstants) for the full end-to-end mechanism.</summary>
public class TestAuthHandler : AuthenticationHandler<TestAuthSchemeOptions>
{
    private readonly TestUserProvisioner _userProvisioner;

    public TestAuthHandler(
        IOptionsMonitor<TestAuthSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        TestUserProvisioner userProvisioner)
        : base(options, logger, encoder)
    {
        _userProvisioner = userProvisioner;
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Context.Request.Headers.TryGetValue(TestAuthHandlerConstants.MockUserPermissionHeader, out var headerValues))
            return Task.FromResult(AuthenticateResult.NoResult());

        var raw = headerValues.ToString();
        List<PermissionConstants> permissions;
        try
        {
            permissions = raw == "-"
                ? []
                : raw
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(x => Enum.Parse<PermissionConstants>(x))
                    .ToList();
        }
        catch (Exception ex)
        {
            return Task.FromResult(AuthenticateResult.Fail(ex));
        }

        var userId = _userProvisioner.GetOrCreateUserId(permissions);

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Email, $"{userId}@test.local"),
            new Claim(UserFederationMiddleware.TenantIdClaimType, _userProvisioner.TenantId.ToString()),
        };
        var identity = new ClaimsIdentity(claims, TestAuthHandlerConstants.SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, TestAuthHandlerConstants.SchemeName);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
