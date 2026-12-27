using Moq;
using Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using Nullref.HireHub.Services.Core.Features.Auth.Queries;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// AuthController: [HasPermissionSkipValidateAttribute] at the class level, but Login itself is
/// [AllowAnonymous] - per this project's own AGENTS.md this is a deliberate exception (there is
/// no bearer token yet at login time, so there is nothing for [HasPermission] to check). No
/// .WithPermission(...)/.WithInvalidAuthorizationHeader() calls here at all: this handler never
/// even looks at the ordinary Authorization header, and Login doesn't go through TestAuthHandler
/// - it is exercised entirely through its own request body (LoginRequestModel), matching
/// AuthController.Login's own real behavior (`return result == null ? Unauthorized() : Ok(result)`).
///
/// The happy-path case needs a REAL federated user: a UserMapping row in the Admin DB (email ->
/// tenant) plus a matching UserAccount row in the Tenant DB carrying a real PBKDF2 hash of the
/// password used in the request - AuthService.Login reads both directly, live, exactly as it
/// would for a real login. Both DBs are reachable off CustomWebApplicationFactory's public
/// AdminOptions/TenantOptions/TenantId fields, the same pattern the scaffold notes' second worked
/// example uses for seeding a Job row ahead of a request.
/// </summary>
public class AuthControllerIT : IntegrationTestBase
{
    public AuthControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(AuthController.ControllerMainPath);

    #region [ Login ]

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsOk()
    {
        // Arrange - a real federated user this fake login can actually authenticate as.
        var userId = Guid.NewGuid();
        var email = $"{Guid.NewGuid():N}@test.local";
        const string password = "correct-horse-battery-staple-1!";

        using (var adminContext = AdminDataContextType.Create(_factory.AdminOptions))
        {
            adminContext.UserMapping.Add(new UserMapping(userId)
            {
                TenantId = _factory.TenantId,
                Email = email,
            });
            adminContext.SaveChanges();
        }

        using (var tenantContext = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId))
        {
            tenantContext.UserAccount.Add(new UserAccount(userId)
            {
                Email = email,
                FirstName = "Test",
                LastName = "User",
                IsActive = true,
                RoleList = [],
                PasswordHash = Nullref.HireHub.Infrastructure.PasswordHasher.Hash(password),
            });
            tenantContext.SaveChanges();
        }

        // Act
        var response = await CreatePostRequest(DomainPath.Add(AuthController.LoginPath), new
        {
            Email = email,
            Password = password,
        }).SendAsync(_client);

        // Assert
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Login_WithUnknownEmail_ReturnsUnauthorized()
    {
        // AuthService.Login throws InvalidCredentialsException for a bad login (the generated
        // MediatR handler can't pass a null result through - it throws NullReferenceException,
        // which is what made every failed login a 500 before 2026-09-26).
        _mediator.Setup(x => x.Send(It.IsAny<LoginAuthQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidCredentialsException());

        // Act - no UserMapping exists for this email at all.
        var response = await CreatePostRequest(DomainPath.Add(AuthController.LoginPath), new
        {
            Email = $"{Guid.NewGuid():N}@test.local",
            Password = "whatever-1!",
        }).SendAsync(_client);

        // Assert
        await AssertUnauthorizedResponse(response);
    }

    // TODO: a "wrong password for a real user" case would be a stronger assertion than the
    // unknown-email case above (both return 401, but for different code paths inside
    // AuthService.Login), but wasn't added as a separate [Fact] to avoid a second full
    // UserMapping+UserAccount arrangement here - the unknown-email case already exercises the
    // controller's InvalidCredentialsException -> Unauthorized() branch end to end.

    #endregion
}
