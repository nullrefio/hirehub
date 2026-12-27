using Microsoft.Extensions.DependencyInjection;
using Nullref.Common.ModelBases;
using Nullref.HireHub.RestApi.BackgroundServices;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>The daily worker: when it runs (once per UTC day, from 13:00), that it visits every provisioned tenant under that tenant's scope, that a failing tenant does not stop the others, and that the
/// reminders it triggers are idempotent across ticks.</summary>
public class CredentialExpiryBackgroundServiceTests : CredentialTestBase
{
    private readonly CountingExpiry _spy;
    private readonly Guid _otherTenant = Guid.NewGuid();

    public CredentialExpiryBackgroundServiceTests()
    {
        _spy = new CountingExpiry(BuildExpiry());
    }

    private sealed class CountingExpiry(ICredentialExpiryService inner) : ICredentialExpiryService
    {
        public List<(Guid TenantId, DateOnly Day)> Calls { get; } = [];

        public Func<Guid, bool> Fails { get; set; } = _ => false;

        public Guid CurrentTenant { get; set; }

        public Task<CredentialExpiryRun> SendDueReminders() => throw new NotSupportedException();

        public Task<RenewalReminderResultModel> SendRenewalReminder(Guid credentialId) => throw new NotSupportedException();

        public Task<RenewalReminderResultModel> SendRenewalReminderOn(DateOnly today, DateTime nowUtc, Guid credentialId) => throw new NotSupportedException();

        public async Task<CredentialExpiryRun> SendDueRemindersOn(DateOnly today)
        {
            Calls.Add((CurrentTenant, today));
            if (Fails(CurrentTenant))
                throw new InvalidOperationException("boom");
            return CurrentTenant == Guid.Empty || Fails(CurrentTenant) ? new CredentialExpiryRun(0, 0, 0) : await inner.SendDueRemindersOn(today);
        }
    }

    private CredentialExpiryBackgroundService BuildWorker(ICredentialExpiryService? service = null)
    {
        var services = new ServiceCollection();
        services.AddScoped<UserContextModel>();
        services.AddScoped<IUserContextService>(sp => sp.GetRequiredService<UserContextModel>());
        services.AddScoped(_ => AdminDataContextType.Create(AdminOptions));
        services.AddScoped<ICredentialExpiryService>(sp =>
        {
            _spy.CurrentTenant = sp.GetRequiredService<IUserContextService>().TenantId;
            return service ?? _spy;
        });
        return new CredentialExpiryBackgroundService(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<CredentialExpiryBackgroundService>.Instance);
    }

    private void SeedAdminTenant(Guid id, bool created, bool error)
    {
        using var context = OpenAdminContext();
        context.Tenant.Add(new AdminEntity.Tenant(id) { Name = $"t-{id:N}", Slug = $"t-{id:N}", IsCreated = created, HasCreationError = error });
        context.SaveChanges();
    }

    [Fact]
    public async Task Tick_RunsOncePerUtcDay_FromThirteenHundred_AndNotBefore()
    {
        var worker = BuildWorker();
        var morning = new DateTime(2026, 10, 2, 9, 0, 0, DateTimeKind.Utc);

        Assert.False(await worker.Tick(morning, CancellationToken.None));
        Assert.Empty(_spy.Calls);

        Assert.True(await worker.Tick(morning.AddHours(4), CancellationToken.None));
        Assert.False(await worker.Tick(morning.AddHours(5), CancellationToken.None));
        Assert.Single(_spy.Calls);

        Assert.True(await worker.Tick(morning.AddDays(1).AddHours(4), CancellationToken.None));
        Assert.Equal([new DateOnly(2026, 10, 2), new DateOnly(2026, 10, 3)], _spy.Calls.Select(x => x.Day));
    }

    [Fact]
    public async Task RunOnce_VisitsEveryProvisionedTenant_UnderItsOwnScope_AndSkipsUnprovisionedOnes()
    {
        SeedAdminTenant(_otherTenant, created: true, error: false);
        SeedAdminTenant(Guid.NewGuid(), created: false, error: false);
        SeedAdminTenant(Guid.NewGuid(), created: true, error: true);

        await BuildWorker().RunOnce(new DateOnly(2026, 10, 2), CancellationToken.None);

        Assert.Equal(new[] { TenantId, _otherTenant }.Order(), _spy.Calls.Select(x => x.TenantId).Order());
    }

    [Fact]
    public async Task AFailingTenant_DoesNotStopTheOthers()
    {
        SeedAdminTenant(_otherTenant, created: true, error: false);
        _spy.Fails = id => id == TenantId;

        await BuildWorker().RunOnce(new DateOnly(2026, 10, 2), CancellationToken.None);

        Assert.Equal(2, _spy.Calls.Count);
        Assert.Contains(_spy.Calls, x => x.TenantId == _otherTenant);
    }

    [Fact]
    public async Task ARunOverRealData_RemindsOnce_AndTheNextDaysTickSendsNothingNew()
    {
        var credential = await Upload(Bls, Today.AddDays(30));
        var worker = BuildWorker();
        var noon = new DateTime(Today.Year, Today.Month, Today.Day, 14, 0, 0, DateTimeKind.Utc);

        await worker.RunTenant(TenantId, Today);
        await worker.RunTenant(TenantId, Today);

        Assert.Equal(30, Row(credential.Id).LastReminderDays);
        using var context = OpenTenantContext();
        Assert.Equal(1, context.Notification.Count(x => x.Type == NotificationTypeConstants.DocumentExpiring));
        Assert.True(await worker.Tick(noon, CancellationToken.None));
    }
}
