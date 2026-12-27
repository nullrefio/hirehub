using Nullref.HireHub.Services.Core.Features.Tenant.Models;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// TenantController.Create — the one fully anonymous signup endpoint in this project
/// ([AllowAnonymous], [HasPermissionSkipValidate] at the class level, rate-limited via the
/// "tenant-creation" policy, no [Authorize] at all — see the controller's own class doc comment
/// and AGENTS.md). No 401 test: there is no authenticated/unauthenticated distinction to prove
/// here, the same reasoning the Public*Controller classes in this batch use for their own fully
/// anonymous actions.
/// </summary>
public class TenantControllerIT : IntegrationTestBase
{
    public TenantControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(TenantController.ControllerMainPath);

    [Fact]
    public async Task Create_WithNoAuthHeadersAtAll_ReturnsOk()
    {
        var model = new CreateTenantModel
        {
            TenantName = $"tenant-{Guid.NewGuid():N}",
            CompanyName = "Acme Test Co",
            AdminEmail = $"{Guid.NewGuid():N}@example.com",
            AdminFirstName = "Ada",
            AdminLastName = "Lovelace",
            AdminPassword = "Sup3r$ecurePassw0rd!",
        };

        // Deliberately no .WithPermission()/.WithInvalidAuthorizationHeader() at all — this
        // request carries no auth-related header whatsoever, proving the route truly needs none
        // (TestAuthHandler treats "no X-Mock-User-Permission header" as NoResult(), which would
        // normally 401 an [Authorize]'d action — this controller has none, so it must still
        // succeed).
        var response = await CreatePostRequest(DomainPath, model).SendAsync(_client);

        await AssertOkResponse(response);
    }

    // TODO: unverified interaction, flagged rather than guessed around — CustomWebApplicationFactory
    // rigs Func<Guid, DbContextOptions<TenantDataContextType>> to always return the ONE fixed
    // TenantOptions regardless of the brand-new tenant id TenantProvisioningService.CreateTenant
    // generates (see CustomWebApplicationFactory's own "real production bug" doc comment). That
    // means this test's new tenant's schema-setup/seed step runs against the SAME InMemory
    // database every other test in this class already shares, not an isolated one. InMemory EF
    // does not enforce unique constraints the same way Postgres would, so this is likely harmless
    // (probably just re-seeds an already-seeded Permission/Role catalog into the same tables), but
    // it has not been run against a compiler/InMemory provider to confirm no exception is thrown.
}
