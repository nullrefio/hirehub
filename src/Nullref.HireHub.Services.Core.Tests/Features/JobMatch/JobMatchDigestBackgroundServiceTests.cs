using Microsoft.Extensions.DependencyInjection;
using Nullref.Common.ModelBases;
using Nullref.HireHub.RestApi.BackgroundServices;
using Nullref.HireHub.Services.Core.Features.JobMatch.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.JobMatch;

/// <summary>The weekly digest worker: it runs once per UTC day from 16:00, visits every provisioned tenant under its own scope, one tenant failing does not stop the rest, and the digest it triggers is idempotent across ticks.</summary>
public class JobMatchDigestBackgroundServiceTests : JobMatchTestBase
{
    private readonly Guid _otherTenant = Guid.NewGuid();
    private readonly List<(Guid TenantId, DateTime Now)> _calls = [];
    private Func<Guid, bool> _fails = _ => false;

    private sealed class SpyDigest(List<(Guid TenantId, DateTime Now)> calls, Func<Guid> tenant, Func<Guid, bool> fails, IJobMatchDigestService inner) : IJobMatchDigestService
    {
        public Task<int> SendDigests() => throw new NotSupportedException();

        public async Task<int> SendDigestsOn(DateTime nowUtc)
        {
            calls.Add((tenant(), nowUtc));
            if (fails(tenant()))
                throw new InvalidOperationException("boom");
            return await inner.SendDigestsOn(nowUtc);
        }
    }

    private JobMatchDigestBackgroundService BuildWorker()
    {
        var real = BuildDigest();
        var services = new ServiceCollection();
        services.AddScoped<UserContextModel>();
        services.AddScoped<IUserContextService>(sp => sp.GetRequiredService<UserContextModel>());
        services.AddScoped(_ => AdminDataContextType.Create(AdminOptions));
        services.AddScoped<IJobMatchDigestService>(sp =>
        {
            var tenantId = sp.GetRequiredService<IUserContextService>().TenantId;
            return new SpyDigest(_calls, () => tenantId, _fails, tenantId == TenantId ? real : new NothingDigest());
        });
        return new JobMatchDigestBackgroundService(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<JobMatchDigestBackgroundService>.Instance);
    }

    private sealed class NothingDigest : IJobMatchDigestService
    {
        public Task<int> SendDigests() => Task.FromResult(0);

        public Task<int> SendDigestsOn(DateTime nowUtc) => Task.FromResult(0);
    }

    private void SeedAdminTenant(Guid id, bool created, bool error)
    {
        using var context = OpenAdminContext();
        context.Tenant.Add(new AdminEntity.Tenant(id) { Name = $"t-{id:N}", Slug = $"t-{id:N}", IsCreated = created, HasCreationError = error });
        context.SaveChanges();
    }

    [Fact]
    public async Task Tick_RunsOncePerUtcDay_FromSixteenHundred_AndNotBefore()
    {
        var worker = BuildWorker();
        var morning = new DateTime(2026, 10, 2, 9, 0, 0, DateTimeKind.Utc);

        Assert.False(await worker.Tick(morning, CancellationToken.None));
        Assert.Empty(_calls);

        Assert.True(await worker.Tick(morning.AddHours(8), CancellationToken.None));
        Assert.False(await worker.Tick(morning.AddHours(9), CancellationToken.None));
        Assert.Single(_calls);

        Assert.True(await worker.Tick(morning.AddDays(1).AddHours(8), CancellationToken.None));
        Assert.Equal(2, _calls.Count);
    }

    [Fact]
    public async Task RunOnce_VisitsEveryProvisionedTenant_AndSkipsUnprovisionedOnes_AndAFailureDoesNotStopTheRest()
    {
        SeedAdminTenant(_otherTenant, created: true, error: false);
        SeedAdminTenant(Guid.NewGuid(), created: false, error: false);
        SeedAdminTenant(Guid.NewGuid(), created: true, error: true);
        _fails = id => id == _otherTenant;

        await BuildWorker().RunOnce(DateTime.UtcNow, CancellationToken.None);

        Assert.Equal(2, _calls.Count);
        Assert.Contains(_calls, x => x.TenantId == TenantId);
        Assert.Contains(_calls, x => x.TenantId == _otherTenant);
    }

    [Fact]
    public async Task ADigestTriggeredTwice_ThroughTheWorker_SendsOnce()
    {
        await BuildAvailability().Save(Open());
        SeedJob();
        var worker = BuildWorker();

        await worker.RunOnce(DateTime.UtcNow, CancellationToken.None);
        await worker.RunOnce(DateTime.UtcNow, CancellationToken.None);

        Assert.Single(Rows(), x => x.Type == NotificationTypeConstants.JobMatches);
    }
}
