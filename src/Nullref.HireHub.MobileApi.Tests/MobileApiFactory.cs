using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Services;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>
/// Boots the REAL MobileApi Program.cs (real JWT schemes, fallback policy, real mediator) against isolated in-memory databases.
/// The JWT keys are the Development fallbacks of the host's AuthInstaller (install-time configuration is read before this factory adds its own, so keys
/// cannot be injected here; the issuer and audiences come from the host's appsettings.json). The test assembly's <see cref="ProbeController"/> is added as an application part so the fallback policy can be observed on a
/// controller that carries no authorization attribute; the architecture rule is checked against the MobileApi assembly only.
/// </summary>
public class MobileApiFactory : WebApplicationFactory<Program>
{
    public readonly Guid TenantId = Guid.NewGuid();

    /// <summary>A second tenant with its OWN empty in-memory database, for the tests that prove one agency's data is invisible to another (a tenant row with this id and
    /// any slug is served from <see cref="OtherTenantOptions"/>; every other tenant id shares the main database).</summary>
    public readonly Guid OtherTenantId = Guid.NewGuid();

    public readonly DbContextOptions<TenantDataContextType> OtherTenantOptions = new DbContextOptionsBuilder<TenantDataContextType>()
        .UseInMemoryDatabase($"tenant-other-{Guid.NewGuid():N}")
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
        .Options;

    /// <summary>Every email the host sends (the candidate sign-in link and code), instead of the outbox file placeholder.</summary>
    public readonly CapturingEmailSender Emails = new();

    /// <summary>The parser of the recruiter app's CV capture, replaced by a fake whose answer a test sets (the real engine reads text out of real documents, which a test cannot build).</summary>
    public readonly FakeCaptureParser CaptureParser = new();

    /// <summary>Extra configuration for ONE test's host (set before the first request, i.e. before the host is built).</summary>
    public Dictionary<string, string?> ExtraSettings { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var dbName = Guid.NewGuid().ToString("N");
        var adminOptions = new DbContextOptionsBuilder<AdminDataContextType>()
            .UseInMemoryDatabase($"admin-{dbName}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var tenantOptions = new DbContextOptionsBuilder<TenantDataContextType>()
            .UseInMemoryDatabase($"tenant-{dbName}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                // Non-empty so the data-context registration's fail-fast never fires; the registrations are replaced below.
                ["ConnectionString"] = "Host=localhost;Database=test;Username=test;Password=test",
                ["FakeAws"] = "true",
                ["DocumentStorage:FakeFolder"] = Path.Combine("hirehub-test-fake-s3", Guid.NewGuid().ToString("N")),
                ["EmailOutboxPath"] = Path.Combine(Path.GetTempPath(), "hirehub-mobile-test-emails", Guid.NewGuid().ToString("N")),
                ["Mobile:MinSupportedVersion"] = "1.2.3",
                ["Mobile:SupportEmail"] = "help@hirehub.test",
                ["Mobile:Features:CredentialWallet"] = "true",
                ["Mobile:Features:Availability"] = "true",
                ["Mobile:Features:JobMatches"] = "false",
                ["PublicSiteBaseUrl"] = "https://hirehub.test",
            });
            config.AddInMemoryCollection(ExtraSettings);
        });

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<AdminDataContextType>>();
            services.AddSingleton(adminOptions);

            services.RemoveAll<Func<Guid, DbContextOptions<TenantDataContextType>>>();
            services.AddSingleton<Func<Guid, DbContextOptions<TenantDataContextType>>>(_ => id => id == OtherTenantId ? OtherTenantOptions : tenantOptions);

            services.RemoveAll<TenantDataContextType>();
            services.AddTransient(_ => TenantDataContextType.Create(tenantOptions, TenantId));

            services.RemoveAll<IResumeCaptureParser>();
            services.AddSingleton<IResumeCaptureParser>(CaptureParser);

            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Emails);

            services.AddControllers().AddApplicationPart(typeof(ProbeController).Assembly);
        });
    }
}

/// <summary>A capture parser that answers what the test says (null = the engine found nothing).</summary>
public class FakeCaptureParser : IResumeCaptureParser
{
    public ResumeCaptureFieldsModel? Result { get; set; }

    public Task<ResumeCaptureFieldsModel?> Parse(byte[] fileBytes, string fileExtension) => Task.FromResult(Result);
}
