using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Moq;
using Nullref.HireHub.Services.Core.Features.Tenant.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using DemographicDataContextType = Nullref.HireHub.DataStorage.DemographicDataContext.DemographicDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests;

/// <summary>
/// Boots the real Program.cs/Startup pipeline (WebApplicationFactory&lt;Program&gt;, not generic
/// over TStartup — HireHub has one entry point, same as northwindtherapy) against three isolated
/// InMemory EF Core databases (Admin/Tenant/Demographic — unique names per factory instance, so
/// each concrete IT class, one factory per class via IClassFixture, gets its own dataset without
/// stepping on other test classes), plus a fake authentication scheme (see
/// TestAuthentication.cs) that stands in for HireHub's real JWT/permission layer.
///
/// This combines the two reference patterns the scaffold brief calls out, because HireHub sits
/// exactly between them:
///   - Like northwindtherapy's CustomWebApplicationFactory (WebsiteApi.Tests) — no IMediator to
///     mock (HireHub controllers take feature services directly via constructor injection), so
///     this factory swaps the real Npgsql DbContexts for InMemory ones and lets every request
///     hit REAL services and REAL (if in-memory) data, rather than mocking one central seam.
///   - Like the reference project's CustomWebApplicationFactory/BaseApplicationFactory — HireHub, UNLIKE
///     northwindtherapy, has a real multi-tenant context and a real JWT+permission auth layer that
///     must be faked per request, the same problem the reference project already solved (a custom
///     AddScheme/AuthenticationHandler test caller can drive per-request). See
///     TestAuthentication.cs for why this hand-ports that mechanism instead of reusing
///     Nullref.Common.Testing.MockAuthenticationHandler as-is.
///
/// One fixed TenantId per factory instance. Every InMemory-backed transient
/// TenantDataContextType/DemographicDataContextType consumer in this test process is pointed at
/// THIS one tenant regardless of what IUserContextService.TenantId would otherwise resolve to —
/// deliberate, since every request in one factory/IClassFixture is arranged to authenticate as a
/// user of this one tenant anyway (see TestAuthHandler).
/// </summary>
public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    public readonly Guid TenantId = Guid.NewGuid();

    public readonly DbContextOptions<AdminDataContextType> AdminOptions;
    public readonly DbContextOptions<TenantDataContextType> TenantOptions;
    public readonly DbContextOptions<DemographicDataContextType> DemographicOptions;

    private readonly Mock<IMediator> _mediatorMock;

    public CustomWebApplicationFactory()
    {
        // Create a shared Mock<IMediator> for all requests in this factory/test class.
        // Each test is responsible for setting up its own mocks via _mediator.Setup()
        _mediatorMock = new Mock<IMediator>();

        // Set up a default behavior for MediatR's GENERIC Send<TResponse>(IRequest<TResponse>, ...)
        // overload — every controller action calls this overload (e.g. `mediator.Send(query)`
        // where query : IRequest<TResponse>), NOT the type-erased `Send(object, ...)` overload.
        // A previous version of this setup only covered `Send(object, ...)`, which Moq never
        // matches against the generic overload actually invoked, so unset-up requests fell
        // through to Moq's default value provider returning null for `Task<TResponse>` —
        // producing `Ok(null)`, which ASP.NET serializes as 204 NoContent instead of 200 OK.
        //
        // A plain `.Setup(x => x.Send(It.IsAny<It.IsAnyType>(), ...))` does NOT intercept this:
        // Moq's It.IsAnyType matching only applies when the generic type parameter appears
        // directly as a parameter's type, but Send's parameter type is `IRequest<TResponse>`, a
        // constructed generic over TResponse, not TResponse itself. Instead, install a custom
        // DefaultValueProvider — the mechanism Moq itself calls whenever an invocation reaches no
        // matching .Setup() — that recognizes a `Task<TResponse>` return type and reflectively
        // constructs a default (parameterless-ctor) instance of TResponse. Individual tests still
        // override this with more specific `_mediator.Setup(x => x.Send(It.IsAny<
        // SomeSpecificQuery>(), ...))` calls when they need particular fake data back.
        _mediatorMock.DefaultValueProvider = new MediatorSendDefaultValueProvider();

        var dbName = Guid.NewGuid().ToString("N");

        AdminOptions = new DbContextOptionsBuilder<AdminDataContextType>()
            .UseInMemoryDatabase($"admin-{dbName}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        TenantOptions = new DbContextOptionsBuilder<TenantDataContextType>()
            .UseInMemoryDatabase($"tenant-{dbName}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        DemographicOptions = new DbContextOptionsBuilder<DemographicDataContextType>()
            .UseInMemoryDatabase($"demographic-{dbName}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        // Same construction TestBase.cs (Services.Core.Tests) already proves works, done here
        // directly instead of through DI so the seed happens exactly once, before the host (and
        // therefore any request) exists.
        using (var seedContext = TenantDataContextType.Create(TenantOptions, TenantId))
        {
            seedContext.Database.EnsureCreated();
            new TenantSeedDataService().Seed(seedContext).GetAwaiter().GetResult();
        }

        using (var adminContext = AdminDataContextType.Create(AdminOptions))
        {
            adminContext.Database.EnsureCreated();
        }

        using (var demographicContext = DemographicDataContextType.Create(DemographicOptions, TenantId))
        {
            demographicContext.Database.EnsureCreated();
        }
    }

    /// <summary>
    /// Returns the shared Mock&lt;IMediator&gt; for this factory instance, allowing test classes
    /// to set up .Setup() mocks per action being tested.
    /// </summary>
    public Mock<IMediator> GetMediatorMock() => _mediatorMock;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                // Non-empty so DataContextInstaller's `?? throw new InvalidOperationException`
                // never fires while InstallServicesAllAssemblies runs during host build (BEFORE
                // ConfigureTestServices below gets a chance to remove/replace anything it
                // registers). The value itself is never connected to — every context
                // registration it produces gets replaced with an InMemory-backed one below.
                ["ConnectionString"] = "Host=localhost;Database=test;Username=test;Password=test",

                // Documents (resumes) go through Nullref.HireHub.DocumentStorage; FakeAws swaps real S3 for the
                // Nullref in-process fake. appsettings.json ships FakeAws false, so without this any resume
                // upload/read in this host would try to reach real AWS. One fresh fake folder (under the OS temp
                // directory) per factory instance/test class, same one-dataset-per-IClassFixture isolation the DB swap
                // above gives every other piece of this factory's state.
                ["FakeAws"] = "true",
                ["DocumentStorage:FakeFolder"] = Path.Combine("hirehub-test-fake-s3", Guid.NewGuid().ToString("N")),

                // Same reasoning as ConnectionString above: appsettings.json ships this as ""
                // and LoggingEmailSender's constructor throws InvalidOperationException the
                // instant it's resolved (e.g. offer-decline/submit flows that send email)
                // unless a non-empty value is supplied here.
                ["EmailOutboxPath"] = Path.Combine(Path.GetTempPath(), "hirehub-test-emails", Guid.NewGuid().ToString("N")),
            });
        });

        builder.ConfigureTestServices(services =>
        {
            // ---- DB swap ----

            services.RemoveAll<DbContextOptions<AdminDataContextType>>();
            services.AddSingleton(AdminOptions);
            // DataContextInstaller's own `services.AddScoped(sp =>
            // AdminDataContextType.Create(sp.GetRequiredService<DbContextOptions<AdminDataContextType>>()))`
            // registration is left exactly as-is — it now resolves our InMemory options instead
            // of the real Npgsql ones, with no further change needed.

            // (Until 2026-09-26 this also registered a bare DbContextOptions<TenantDataContextType>
            // to paper over a real production bug: UserFederationMiddleware and AuthService injected
            // that type, which DataContextInstaller never registers, so every non-anonymous request
            // and every login 500'd on a real backend. Both now take the Func factory below, same
            // as TenantProvisioningService.)
            services.RemoveAll<Func<Guid, DbContextOptions<TenantDataContextType>>>();
            services.AddSingleton<Func<Guid, DbContextOptions<TenantDataContextType>>>(_ => _ => TenantOptions);

            services.RemoveAll<TenantDataContextType>();
            services.AddTransient(_ => TenantDataContextType.Create(TenantOptions, TenantId));

            services.RemoveAll<DemographicDataContextType>();
            services.AddTransient(_ => DemographicDataContextType.Create(DemographicOptions, TenantId));

            // ---- Mediator swap ----

            // Register the mocked IMediator so all requests get the same Mock<IMediator> instance.
            // Controllers call mediator.Send(query/command) which returns fake test data set up via
            // _mediator.Setup() in each concrete test class.
            services.RemoveAll<IMediator>();
            services.AddSingleton(_mediatorMock.Object);

            // ---- Auth swap ----

            services.AddSingleton(new TestUserProvisioner(AdminOptions, TenantOptions, TenantId));

            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = TestAuthHandlerConstants.SchemeName;
                options.DefaultChallengeScheme = TestAuthHandlerConstants.SchemeName;
                options.DefaultScheme = TestAuthHandlerConstants.SchemeName;
            }).AddScheme<TestAuthSchemeOptions, TestAuthHandler>(TestAuthHandlerConstants.SchemeName, _ => { });
            // AuthInstaller already called AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            // .AddJwtBearer(...) during the real host build above — this doesn't remove that
            // scheme, it just adds ours alongside it and re-points the default scheme options at
            // ours, the exact same "call AddAuthentication again in ConfigureTestServices" shape
            // the reference project's own BaseApplicationFactory.SetupMockAuthentication uses (proven to
            // work there). Every controller in this project uses plain [Authorize] with no
            // explicit scheme, so the default scheme is all that matters.

            services.RemoveAll<IHostedService>();
        });
    }
}

/// <summary>
/// Moq DefaultValueProvider (see CustomWebApplicationFactory's constructor) that special-cases
/// `Task&lt;TResponse&gt;`-returning methods — i.e. MediatR's `ISender.Send&lt;TResponse&gt;`
/// overload — by reflectively creating a default (parameterless-ctor) TResponse instance and
/// wrapping it in a completed Task, instead of Moq's own default of `Task.FromResult&lt;TResponse&gt;
/// (default)`, which for a reference-type TResponse is a completed Task wrapping null. All of the
/// HireHub *Model DTOs returned by controller actions have public parameterless constructors, so
/// this always succeeds for real request/response pairs; it falls back to Moq's own empty
/// default provider for anything that isn't a `Task&lt;T&gt;` (e.g. Moq's other own default-value
/// bookkeeping) or whose T has no parameterless constructor.
/// </summary>
public class MediatorSendDefaultValueProvider : LookupOrFallbackDefaultValueProvider
{
    public MediatorSendDefaultValueProvider()
    {
        Register(typeof(Task<>), (type, mock) =>
        {
            var responseType = type.GetGenericArguments()[0];
            object? result;
            try
            {
                result = Activator.CreateInstance(responseType);
            }
            catch (MissingMethodException)
            {
                result = null;
            }

            var fromResult = typeof(Task)
                .GetMethod(nameof(Task.FromResult))!
                .MakeGenericMethod(responseType);
            return fromResult.Invoke(null, [result])!;
        });
    }
}
