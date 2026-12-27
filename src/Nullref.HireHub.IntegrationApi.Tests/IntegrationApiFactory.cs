using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nullref.HireHub.Services.Core.Features.Tenant.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntity = Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>
/// Boots the REAL IntegrationApi Program.cs (real ApiToken authentication, real mediator, real services)
/// against isolated in-memory Admin and Tenant databases, following RestApi.Tests' real-auth factories.
/// One host, and therefore one API-token cache, per test class (IClassFixture). There is no demographic
/// database at all: the host does not register one.
///
/// The test assembly's own controllers (<see cref="ProbeController"/>) are added as an application part so
/// the middleware context and the exception handlers can be observed; the architecture tests scan only the
/// IntegrationApi assembly, so the probe never counts as a product controller.
/// </summary>
public class IntegrationApiFactory : WebApplicationFactory<Program>
{
    public readonly Guid TenantId = Guid.NewGuid();

    /// <summary>An active client ("board-a", "Board A") seeded into the tenant database; the client
    /// most test tokens are bound to. Every tenant id maps to the same in-memory tenant database here.</summary>
    public readonly Guid DefaultClientId;
    public readonly DbContextOptions<AdminDataContextType> AdminOptions;
    public readonly DbContextOptions<TenantDataContextType> TenantOptions;

    public IntegrationApiFactory()
    {
        var dbName = Guid.NewGuid().ToString("N");

        AdminOptions = new DbContextOptionsBuilder<AdminDataContextType>()
            .UseInMemoryDatabase($"admin-{dbName}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        TenantOptions = new DbContextOptionsBuilder<TenantDataContextType>()
            .UseInMemoryDatabase($"tenant-{dbName}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        using (var tenant = TenantDataContextType.Create(TenantOptions, TenantId))
        {
            tenant.Database.EnsureCreated();
            new TenantSeedDataService().Seed(tenant).GetAwaiter().GetResult();
        }

        DefaultClientId = SeedClient("board-a", "Board A");

        using var admin = AdminDataContextType.Create(AdminOptions);
        admin.Database.EnsureCreated();
        admin.Tenant.Add(new AdminEntity.Tenant(TenantId) { Name = "Acme", Slug = "acme", IsCreated = true });
        admin.SaveChanges();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                // Non-empty so the data-context registration's fail-fast never fires; every context
                // registration it produces is replaced with an in-memory one below.
                ["ConnectionString"] = "Host=localhost;Database=test;Username=test;Password=test",
                ["FakeAws"] = "true",
                ["DocumentStorage:FakeFolder"] = Path.Combine("hirehub-test-fake-s3", Guid.NewGuid().ToString("N")),
                ["PublicSiteBaseUrl"] = "https://hirehub.example",
                ["EmailOutboxPath"] = Path.Combine(Path.GetTempPath(), "hirehub-int-test-emails", Guid.NewGuid().ToString("N")),
            });
        });

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<AdminDataContextType>>();
            services.AddSingleton(AdminOptions);

            services.RemoveAll<Func<Guid, DbContextOptions<TenantDataContextType>>>();
            services.AddSingleton<Func<Guid, DbContextOptions<TenantDataContextType>>>(_ => _ => TenantOptions);

            services.RemoveAll<TenantDataContextType>();
            services.AddTransient(_ => TenantDataContextType.Create(TenantOptions, TenantId));

            services.AddControllers().AddApplicationPart(typeof(ProbeController).Assembly);
        });
    }

    /// <summary>Inserts an integration client straight into the tenant database and returns its id.</summary>
    public Guid SeedClient(string slug, string name, bool isActive = true, string? sourceLabel = null, Guid? defaultPipelineId = null, Guid? defaultRecruiterUserId = null, bool canReadPostings = false, bool canManageUsers = false, bool sendUserInvites = true, bool linkExistingUsers = false, Guid? defaultUserRoleId = null, List<TenantEntity.IntegrationClientUserRole>? userRoleMapping = null)
    {
        using var tenant = TenantDataContextType.Create(TenantOptions, TenantId);
        var client = new TenantEntity.IntegrationClient
        {
            Name = name,
            Slug = slug,
            SourceLabel = sourceLabel ?? name,
            IsActive = isActive,
            DefaultPipelineId = defaultPipelineId,
            DefaultRecruiterUserId = defaultRecruiterUserId,
            CanReadPostings = canReadPostings,
            CanManageUsers = canManageUsers,
            SendUserInvites = sendUserInvites,
            LinkExistingUsers = linkExistingUsers,
            DefaultUserRoleId = defaultUserRoleId,
            UserRoleMapping = userRoleMapping ?? [],
        };
        tenant.IntegrationClient.Add(client);
        tenant.SaveChanges();
        return client.Id;
    }

    /// <summary>Flips a client's IsActive straight in the database, bypassing IntegrationClientService, so the
    /// client cache is NOT evicted (used to observe the cache).</summary>
    public void SetClientActiveBehindTheCache(Guid clientId, bool isActive)
    {
        using var tenant = TenantDataContextType.Create(TenantOptions, TenantId);
        tenant.IntegrationClient.Single(x => x.Id == clientId).IsActive = isActive;
        tenant.SaveChanges();
    }

    /// <summary>Inserts a token row straight into the Admin database and returns its id. Pass
    /// <paramref name="integrationClientId"/> to bind it to a client; the default leaves it a legacy unbound token.</summary>
    public Guid InsertToken(string plaintext, Guid tenantId, DateTime? expiresAt, string name = "inserted", Guid? integrationClientId = null)
    {
        using var admin = AdminDataContextType.Create(AdminOptions);
        var row = new AdminEntity.ApiToken
        {
            TenantId = tenantId,
            Name = name,
            TokenHash = Nullref.HireHub.Services.Core.Features.ApiToken.Services.ApiTokenHasher.Hash(plaintext),
            ExpiresAt = expiresAt,
            IntegrationClientId = integrationClientId,
        };
        admin.ApiToken.Add(row);
        admin.SaveChanges();
        return row.Id;
    }
}
