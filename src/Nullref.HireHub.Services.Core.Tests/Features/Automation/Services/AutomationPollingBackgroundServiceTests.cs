using Nullref.Common.ModelBases.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nullref.Common.ModelBases;
using Nullref.HireHub.Services.Core.Features.Automation.Services;
using Nullref.HireHub.Services.Core.Features.DistributedLock.Services;
using Nullref.HireHub.Services.Core.Features.Feedback.Services;
using Nullref.HireHub.Services.Core.Features.RecordKeeping.Services;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Services;
using Nullref.HireHub.Services.Core.Features.Sla.Services;
using Nullref.HireHub.RestApi.BackgroundServices;

namespace Nullref.HireHub.Services.Core.Tests.Features.Automation.Services;

/// <summary>
/// TIER0-CHUNK17-SPEC.md §10 -- AutomationPollingBackgroundService. Unlike every other test in
/// this project, this one does not go through TestBase's single-tenant, hand-constructed-service
/// pattern (GetService&lt;T&gt;()): PollOnce's whole point is to iterate MULTIPLE tenants, each
/// resolving its own tenant-scoped IAutomationTriggerService/TenantDataContext through a real
/// IServiceScopeFactory (see AutomationPollingBackgroundService's own doc comment for why that's
/// the correct shape for a singleton BackgroundService). So this file builds a small, hand-wired
/// ServiceCollection instead -- just enough of DataContextInstaller/AuthInstaller's real
/// registrations (IUserContextService reading/driving TenantId, a transient TenantDataContext
/// keyed off it, a scoped AdminDataContext) for PollOnce to do real, multi-tenant scope-per-unit-
/// of-work resolution against real (InMemory) per-tenant databases -- plus a recording
/// IAutomationTriggerService in place of the real one, the same "verify the call, don't re-test
/// Fire's own logic here" boundary TicketServiceTests/CandidateServiceTests already draw around
/// IAutomationTriggerService (Session 2's own AutomationCallSiteTests) -- Fire's own dedupe/
/// batch-cap/condition logic is AutomationTriggerServiceTests' job, not this file's.
///
/// TIER0-CHUNK18-SPEC.md §10 (Session 2) extends this same fixture with a recording
/// IStaleCandidateAlertService in place of the real one, covering PollSlaDigestsOnce/
/// PollSlaDigestForTenant -- the new, independent SLA-digest loop's own tenant-iteration method
/// pair. The single most important test added here is
/// PollSlaDigestsOnce_TenantWithAutomationsDisabledButSlaAlertingEnabled_StillRunsTheDigestStep,
/// which proves Decision 16 (the SLA loop never nests its tenant's own SlaAlertingEnabled check
/// inside, or shares, Company.AutomationsEnabled) against real code, not just by inspection.
///
/// PollOnce/PollSlaDigestsOnce/PollSlaDigestForTenant are `internal` on
/// AutomationPollingBackgroundService specifically so this project (which already references
/// Nullref.HireHub.RestApi for CheckPermissionFilter/HasPermissionAttribute, via that project's
/// own InternalsVisibleTo) can drive a poll tick directly, without waiting on the real
/// PeriodicTimer. PollTenant itself is `private` (TIER0-CHUNK18-SPEC.md Session 0 §2 item 4
/// corrected this class's own doc comment, which previously claimed otherwise) -- nothing here
/// calls it directly either.
/// </summary>
public sealed class AutomationPollingBackgroundServiceTests : IDisposable
{
    private readonly Guid _tenantA = Guid.NewGuid();
    private readonly Guid _tenantB = Guid.NewGuid();
    private readonly DbContextOptions<AdminDataContextType> _adminOptions;
    private readonly Dictionary<Guid, DbContextOptions<TenantDataContextType>> _tenantOptionsById;
    private readonly RecordingAutomationTriggerService _triggerSpy = new();
    private readonly DigestSpy _digestSpy = new();
    private readonly RetentionPurgeSpy _retentionPurgeSpy = new();
    private readonly FeedbackSpy _feedbackSpy = new();
    private readonly FeedbackSpy _weeklyDigestSpy = new();
    private readonly InMemoryDistributedLockService _distributedLock = new();

    public AutomationPollingBackgroundServiceTests()
    {
        var dbName = Guid.NewGuid().ToString("N");

        _adminOptions = new DbContextOptionsBuilder<AdminDataContextType>()
            .UseInMemoryDatabase($"poll-admin-{dbName}")
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _tenantOptionsById = new Dictionary<Guid, DbContextOptions<TenantDataContextType>>
        {
            [_tenantA] = new DbContextOptionsBuilder<TenantDataContextType>()
                .UseInMemoryDatabase($"poll-tenant-a-{dbName}")
                .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
                .Options,
            [_tenantB] = new DbContextOptionsBuilder<TenantDataContextType>()
                .UseInMemoryDatabase($"poll-tenant-b-{dbName}")
                .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
                .Options,
        };
    }

    [Fact]
    public async Task PollOnce_OneTenantsFireThrowing_DoesNotStopALaterTenantInTheSameTick()
    {
        SeedTenant(_tenantA);
        var poisonedTicketId = SeedEligibleTicket(_tenantA, triggerDays: 5, staleDays: 10);
        _triggerSpy.PoisonTicketIds.Add(poisonedTicketId);

        SeedTenant(_tenantB);
        var healthyTicketId = SeedEligibleTicket(_tenantB, triggerDays: 5, staleDays: 10);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        // Tenant A's Fire call throws (simulating a broken connection string / mid-migration
        // schema / any unexpected exception, TIER0-CHUNK17-SPEC.md §5 item 3) -- must not prevent
        // tenant B, polled in the same tick, from having Fire called for its own eligible ticket.
        await service.PollOnce(CancellationToken.None);

        Assert.DoesNotContain(poisonedTicketId, _triggerSpy.FiredTicketIds);
        Assert.Contains(healthyTicketId, _triggerSpy.FiredTicketIds);
    }

    [Fact]
    public async Task PollOnce_TenantWithAutomationsDisabled_IsSkippedWithoutFiringAnyRule()
    {
        SeedTenant(_tenantA, automationsEnabled: false);
        // An eligible rule AND an eligible (stale) ticket both exist -- if the kill-switch check
        // were not the very first thing PollTenant does, this ticket would fire.
        var ticketId = SeedEligibleTicket(_tenantA, triggerDays: 5, staleDays: 10);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollOnce(CancellationToken.None);

        Assert.Empty(_triggerSpy.FiredTicketIds);
        Assert.DoesNotContain(ticketId, _triggerSpy.FiredTicketIds);
    }

    /// <summary>Chunk 54c: the second time-based trigger. A rule "assignment ending in 21 days" fires for the hired ticket of an Active assignment with 21 days or fewer left, and for no other.</summary>
    [Fact]
    public async Task PollOnce_AssignmentEndingInDaysRule_FiresForActiveAssignmentsInsideTheWindowOnly()
    {
        SeedTenant(_tenantA);
        SeedEndingRule(_tenantA, triggerDays: 21);
        var inside = SeedEndingAssignment(_tenantA, endsInDays: 21);       // the edge: 21 days left
        var today = SeedEndingAssignment(_tenantA, endsInDays: 0);          // last day
        var outside = SeedEndingAssignment(_tenantA, endsInDays: 22);
        var endedEarly = SeedEndingAssignment(_tenantA, endsInDays: 5, stored: AssignmentStatusConstants.EndedEarly);
        var cancelled = SeedEndingAssignment(_tenantA, endsInDays: 5, stored: AssignmentStatusConstants.Cancelled);
        var over = SeedEndingAssignment(_tenantA, endsInDays: -1);
        var notStarted = SeedEndingAssignment(_tenantA, endsInDays: 15, startedDaysAgo: -2);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollOnce(CancellationToken.None);

        Assert.Equal(new[] {inside, today}.OrderBy(x => x).ToArray(), _triggerSpy.FiredTicketIds.OrderBy(x => x).ToArray());
        Assert.All(_triggerSpy.FiredKinds, kind => Assert.Equal(AutomationTriggerKindConstants.AssignmentEndingInDays, kind));
        Assert.DoesNotContain(outside, _triggerSpy.FiredTicketIds);
        Assert.DoesNotContain(endedEarly, _triggerSpy.FiredTicketIds);
        Assert.DoesNotContain(cancelled, _triggerSpy.FiredTicketIds);
        Assert.DoesNotContain(over, _triggerSpy.FiredTicketIds);
        Assert.DoesNotContain(notStarted, _triggerSpy.FiredTicketIds);
    }

    [Fact]
    public async Task PollOnce_AssignmentEndingInDaysRule_WithNoActiveRule_OrWithAutomationsOff_FiresNothing()
    {
        SeedTenant(_tenantA);
        SeedEndingAssignment(_tenantA, endsInDays: 5);
        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollOnce(CancellationToken.None);
        Assert.Empty(_triggerSpy.FiredTicketIds);   // no rule

        SeedTenant(_tenantB, automationsEnabled: false);
        SeedEndingRule(_tenantB, triggerDays: 21);
        SeedEndingAssignment(_tenantB, endsInDays: 5);

        await service.PollOnce(CancellationToken.None);
        Assert.Empty(_triggerSpy.FiredTicketIds);   // kill switch
    }

    [Fact]
    public async Task PollOnce_AssignmentEndingInDaysRule_ScopedToAJob_FiresOnlyForThatJobsAssignments()
    {
        SeedTenant(_tenantA);
        var scoped = SeedEndingAssignment(_tenantA, endsInDays: 5, out var jobId);
        var other = SeedEndingAssignment(_tenantA, endsInDays: 5);
        SeedEndingRule(_tenantA, triggerDays: 21, jobId: jobId);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollOnce(CancellationToken.None);

        Assert.Equal(new[] {scoped}, _triggerSpy.FiredTicketIds.ToArray());
        Assert.DoesNotContain(other, _triggerSpy.FiredTicketIds);
    }

    /// <summary>Chunk 58b: the third time-based trigger. A "submittal awaiting feedback" rule fires for the ticket of a submittal that is still waiting and was sent more than Company.SubmittalFeedbackHours ago, and for no other.</summary>
    [Fact]
    public async Task PollOnce_SubmittalAwaitingFeedbackRule_FiresForWaitingSubmittalsPastTheWindowOnly()
    {
        SeedTenant(_tenantA);
        SeedSubmittalRule(_tenantA);
        var sent = SeedSubmittalTicket(_tenantA, SubmittalStatusConstants.Sent, hoursAgo: 49);
        var reviewing = SeedSubmittalTicket(_tenantA, SubmittalStatusConstants.ClientReviewing, hoursAgo: 200);
        var edge = SeedSubmittalTicket(_tenantA, SubmittalStatusConstants.Sent, hoursAgo: 47.9);
        var fresh = SeedSubmittalTicket(_tenantA, SubmittalStatusConstants.Sent, hoursAgo: 2);
        var answered = SeedSubmittalTicket(_tenantA, SubmittalStatusConstants.InterviewRequested, hoursAgo: 200);
        var withdrawn = SeedSubmittalTicket(_tenantA, SubmittalStatusConstants.Withdrawn, hoursAgo: 200);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollOnce(CancellationToken.None);

        Assert.Equal(new[] {sent, reviewing}.OrderBy(x => x).ToArray(), _triggerSpy.FiredTicketIds.OrderBy(x => x).ToArray());
        Assert.All(_triggerSpy.FiredKinds, kind => Assert.Equal(AutomationTriggerKindConstants.SubmittalAwaitingFeedback, kind));
        Assert.DoesNotContain(edge, _triggerSpy.FiredTicketIds);
        Assert.DoesNotContain(fresh, _triggerSpy.FiredTicketIds);
        Assert.DoesNotContain(answered, _triggerSpy.FiredTicketIds);
        Assert.DoesNotContain(withdrawn, _triggerSpy.FiredTicketIds);
    }

    [Fact]
    public async Task PollOnce_SubmittalAwaitingFeedbackRule_UsesTheCompanysFeedbackHours()
    {
        SeedTenant(_tenantA);
        SeedSubmittalRule(_tenantA);
        SetFeedbackHours(_tenantA, 12);
        var late = SeedSubmittalTicket(_tenantA, SubmittalStatusConstants.Sent, hoursAgo: 13);
        var inside = SeedSubmittalTicket(_tenantA, SubmittalStatusConstants.Sent, hoursAgo: 11);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollOnce(CancellationToken.None);

        Assert.Equal(new[] {late}, _triggerSpy.FiredTicketIds.ToArray());
        Assert.DoesNotContain(inside, _triggerSpy.FiredTicketIds);
    }

    [Fact]
    public async Task PollOnce_SubmittalAwaitingFeedbackRule_WithNoActiveRule_OrWithAutomationsOff_OrScopedToAJob_FiresAsExpected()
    {
        SeedTenant(_tenantA);
        var scoped = SeedSubmittalTicket(_tenantA, SubmittalStatusConstants.Sent, hoursAgo: 72, out var jobId);
        var other = SeedSubmittalTicket(_tenantA, SubmittalStatusConstants.Sent, hoursAgo: 72);
        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollOnce(CancellationToken.None);
        Assert.Empty(_triggerSpy.FiredTicketIds);   // no rule

        SeedSubmittalRule(_tenantA, jobId: jobId);
        await service.PollOnce(CancellationToken.None);
        Assert.Equal(new[] {scoped}, _triggerSpy.FiredTicketIds.ToArray());
        Assert.DoesNotContain(other, _triggerSpy.FiredTicketIds);

        _triggerSpy.FiredTicketIds.Clear();
        SeedTenant(_tenantB, automationsEnabled: false);
        SeedSubmittalRule(_tenantB);
        var switchedOff = SeedSubmittalTicket(_tenantB, SubmittalStatusConstants.Sent, hoursAgo: 72);
        await service.PollOnce(CancellationToken.None);
        Assert.DoesNotContain(switchedOff, _triggerSpy.FiredTicketIds);   // kill switch
        Assert.Equal(new[] {scoped}, _triggerSpy.FiredTicketIds.ToArray());
    }

    /// <summary>The single most important test in TIER0-CHUNK18-SPEC.md Session 2 (per the
    /// session's own instructions): proves Decision 16 against real code -- a tenant with the
    /// automation engine's kill switch OFF but the independent SLA-digest opt-in ON still gets
    /// its digest step run. If PollSlaDigestForTenant (or SendDigests) ever nested the
    /// SlaAlertingEnabled check inside AutomationsEnabled, or reused PollTenant's own
    /// short-circuit, this tenant would wrongly be skipped and this assertion would fail.</summary>
    [Fact]
    public async Task PollSlaDigestsOnce_TenantWithAutomationsDisabledButSlaAlertingEnabled_StillRunsTheDigestStep()
    {
        SeedTenant(_tenantA, automationsEnabled: false, slaAlertingEnabled: true);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollSlaDigestsOnce(CancellationToken.None);

        Assert.Contains(_tenantA, _digestSpy.CalledTenantIds);
    }

    [Fact]
    public async Task PollSlaDigestsOnce_OneTenantsSendDigestsThrowing_DoesNotStopALaterTenantInTheSameTick()
    {
        SeedTenant(_tenantA, slaAlertingEnabled: true);
        _digestSpy.PoisonTenantIds.Add(_tenantA);

        SeedTenant(_tenantB, slaAlertingEnabled: true);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollSlaDigestsOnce(CancellationToken.None);

        Assert.DoesNotContain(_tenantA, _digestSpy.CalledTenantIds);
        Assert.Contains(_tenantB, _digestSpy.CalledTenantIds);
    }

    /// <summary>Chunk 50a -- the feedback-reminder loop's own flag (Company.FeedbackRemindersEnabled) lives in
    /// IFeedbackReminderService, so the worker calls it for every provisioned tenant, whatever the other switches say.</summary>
    [Fact]
    public async Task PollFeedbackRemindersOnce_TenantWithAutomationsAndSlaDisabled_StillRunsTheReminderStep()
    {
        SeedTenant(_tenantA, automationsEnabled: false, slaAlertingEnabled: false, retentionPurgeEnabled: false);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollFeedbackRemindersOnce(CancellationToken.None);

        Assert.Contains(_tenantA, _feedbackSpy.CalledTenantIds);
    }

    [Fact]
    public async Task PollFeedbackRemindersOnce_OneTenantsSendRemindersThrowing_DoesNotStopALaterTenantInTheSameTick()
    {
        SeedTenant(_tenantA);
        _feedbackSpy.PoisonTenantIds.Add(_tenantA);
        SeedTenant(_tenantB);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollFeedbackRemindersOnce(CancellationToken.None);

        Assert.DoesNotContain(_tenantA, _feedbackSpy.CalledTenantIds);
        Assert.Contains(_tenantB, _feedbackSpy.CalledTenantIds);
    }

    [Fact]
    public async Task PollFeedbackRemindersOnce_SkipsTenantsThatAreNotCreatedYet()
    {
        SeedTenant(_tenantA);
        using (var admin = AdminDataContextType.Create(_adminOptions))
        {
            var tenant = admin.Tenant.Single(x => x.Id == _tenantA);
            tenant.IsCreated = false;
            admin.SaveChanges();
        }

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollFeedbackRemindersOnce(CancellationToken.None);

        Assert.Empty(_feedbackSpy.CalledTenantIds);
    }

    /// <summary>Chunk 63d -- the weekly-digest loop has no Company flag at all (the schedules are the opt-in), so it runs for every provisioned tenant whatever the other switches say.</summary>
    [Fact]
    public async Task PollWeeklyDigestsOnce_TenantWithEveryOtherLoopDisabled_StillRunsTheDigestStep()
    {
        SeedTenant(_tenantA, automationsEnabled: false, slaAlertingEnabled: false, retentionPurgeEnabled: false);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollWeeklyDigestsOnce(CancellationToken.None);

        Assert.Contains(_tenantA, _weeklyDigestSpy.CalledTenantIds);
        Assert.Empty(_feedbackSpy.CalledTenantIds);
    }

    [Fact]
    public async Task PollWeeklyDigestsOnce_OneTenantsSendDueThrowing_DoesNotStopALaterTenantInTheSameTick()
    {
        SeedTenant(_tenantA);
        _weeklyDigestSpy.PoisonTenantIds.Add(_tenantA);
        SeedTenant(_tenantB);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollWeeklyDigestsOnce(CancellationToken.None);

        Assert.DoesNotContain(_tenantA, _weeklyDigestSpy.CalledTenantIds);
        Assert.Contains(_tenantB, _weeklyDigestSpy.CalledTenantIds);
    }

    /// <summary>Chunk 63d follow-up: a second instance that cannot get a tenant's weekly-digest lock skips that tenant (no send, no error), while a tenant whose lock is free is still sent.</summary>
    [Fact]
    public async Task PollWeeklyDigestsOnce_TenantWhoseLockIsHeldElsewhere_IsSkipped_AndALaterTenantIsStillSent()
    {
        SeedTenant(_tenantA);
        SeedTenant(_tenantB);
        await using var otherInstance = await _distributedLock.TryAcquire(AutomationPollingBackgroundService.WeeklyDigestLockName(_tenantA));
        Assert.NotNull(otherInstance);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollWeeklyDigestsOnce(CancellationToken.None);

        Assert.DoesNotContain(_tenantA, _weeklyDigestSpy.CalledTenantIds);
        Assert.Contains(_tenantB, _weeklyDigestSpy.CalledTenantIds);
    }

    [Fact]
    public async Task PollWeeklyDigestsOnce_ReleasesTheLockAfterTheTick_SoTheNextTickSendsAgain()
    {
        SeedTenant(_tenantA);
        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollWeeklyDigestsOnce(CancellationToken.None);
        await service.PollWeeklyDigestsOnce(CancellationToken.None);

        Assert.Equal(2, _weeklyDigestSpy.CalledTenantIds.Count(x => x == _tenantA));
        await using var free = await _distributedLock.TryAcquire(AutomationPollingBackgroundService.WeeklyDigestLockName(_tenantA));
        Assert.NotNull(free);
    }

    [Fact]
    public async Task PollWeeklyDigestsOnce_ReleasesTheLockWhenTheSendThrows()
    {
        SeedTenant(_tenantA);
        _weeklyDigestSpy.PoisonTenantIds.Add(_tenantA);
        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollWeeklyDigestsOnce(CancellationToken.None);

        await using var free = await _distributedLock.TryAcquire(AutomationPollingBackgroundService.WeeklyDigestLockName(_tenantA));
        Assert.NotNull(free);
    }

    [Fact]
    public async Task PollWeeklyDigestsOnce_SkipsTenantsThatAreNotCreatedYet()
    {
        SeedTenant(_tenantA);
        using (var admin = AdminDataContextType.Create(_adminOptions))
        {
            var tenant = admin.Tenant.Single(x => x.Id == _tenantA);
            tenant.IsCreated = false;
            admin.SaveChanges();
        }

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollWeeklyDigestsOnce(CancellationToken.None);

        Assert.Empty(_weeklyDigestSpy.CalledTenantIds);
    }

    /// <summary>TIER0-CHUNK21-SPEC.md Session 4's own required counterpart to
    /// PollSlaDigestsOnce_TenantWithAutomationsDisabledButSlaAlertingEnabled_StillRunsTheDigestStep
    /// above -- proves the third loop's own flag (Company.RetentionPurgeEnabled) is independent of
    /// both AutomationsEnabled and SlaAlertingEnabled: a tenant with the first two OFF and only
    /// RetentionPurgeEnabled ON still gets PurgeEligibleTickets called for it. If
    /// PollRetentionPurgeForTenant ever nested this check inside PollTenant's own short-circuit,
    /// or shared it with the SLA-digest step, this tenant would wrongly be skipped.</summary>
    [Fact]
    public async Task PollRetentionPurgeOnce_TenantWithAutomationsAndSlaDisabledButRetentionPurgeEnabled_StillRunsThePurgeStep()
    {
        SeedTenant(_tenantA, automationsEnabled: false, slaAlertingEnabled: false, retentionPurgeEnabled: true);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollRetentionPurgeOnce(CancellationToken.None);

        Assert.Contains(_tenantA, _retentionPurgeSpy.CalledTenantIds);
    }

    /// <summary>Chunk 57a guardrail 8: the retention tick also runs the retired-client-contact sweep for the tenant.</summary>
    [Fact]
    public async Task PollRetentionPurgeOnce_AlsoRunsTheRetiredClientContactSweep()
    {
        SeedTenant(_tenantA, retentionPurgeEnabled: true);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollRetentionPurgeOnce(CancellationToken.None);

        Assert.Contains(_tenantA, _retentionPurgeSpy.ContactSweepTenantIds);
    }

    /// <summary>The third loop's own sibling of
    /// PollOnce_OneTenantsFireThrowing_DoesNotStopALaterTenantInTheSameTick and
    /// PollSlaDigestsOnce_OneTenantsSendDigestsThrowing_DoesNotStopALaterTenantInTheSameTick above
    /// -- one tenant's PurgeEligibleTickets throwing (a broken connection string, a mid-migration
    /// schema, or -- per this session's own CRITICAL FINDING in RetentionPurgeServiceTests.cs -- a
    /// real per-ticket FK-Restrict failure escaping in some unanticipated way) must not prevent a
    /// later tenant, polled in the same tick, from having its own purge step run. This exercises
    /// PollRetentionPurgeOnce's per-TENANT try/catch specifically (mirroring the other two loops'
    /// own shape exactly); it says nothing about the separate, additional per-TICKET contamination
    /// finding inside a single tenant's own sweep, which is RetentionPurgeServiceTests.cs's own
    /// job to cover.</summary>
    [Fact]
    public async Task PollRetentionPurgeOnce_OneTenantsPurgeThrowing_DoesNotStopALaterTenantInTheSameTick()
    {
        SeedTenant(_tenantA, retentionPurgeEnabled: true);
        _retentionPurgeSpy.PoisonTenantIds.Add(_tenantA);

        SeedTenant(_tenantB, retentionPurgeEnabled: true);

        var service = new AutomationPollingBackgroundService(BuildScopeFactory(), BuildConfiguration(), NullLogger<AutomationPollingBackgroundService>.Instance);

        await service.PollRetentionPurgeOnce(CancellationToken.None);

        Assert.DoesNotContain(_tenantA, _retentionPurgeSpy.CalledTenantIds);
        Assert.Contains(_tenantB, _retentionPurgeSpy.CalledTenantIds);
    }

    /// <summary>Seeds the Admin-DB Tenant row (IsCreated/!HasCreationError, per PollOnce's own
    /// tenant-listing filter) and the tenant's own Company row -- now with both independently-
    /// toggleable flags (TIER0-CHUNK18-SPEC.md §0 Decision 16), AutomationsEnabled and
    /// SlaAlertingEnabled, each defaulted to match this file's pre-Chunk-18 tests unchanged.</summary>
    private void SeedTenant(Guid tenantId, bool automationsEnabled = true, bool slaAlertingEnabled = false, bool retentionPurgeEnabled = false)
    {
        using (var adminContext = AdminDataContextType.Create(_adminOptions))
        {
            adminContext.Tenant.Add(new AdminEntity.Tenant(tenantId)
            {
                Name = $"tenant-{tenantId:N}",
                Slug = $"tenant-{tenantId:N}",
                IsCreated = true,
                HasCreationError = false,
            });
            adminContext.SaveChanges();
        }

        using (var tenantContext = TenantDataContextType.Create(_tenantOptionsById[tenantId], tenantId))
        {
            tenantContext.Company.Add(new TenantEntity.Company
            {
                Name = "Acme",
                AutomationsEnabled = automationsEnabled,
                SlaAlertingEnabled = slaAlertingEnabled,
                RetentionPurgeEnabled = retentionPurgeEnabled,
            });
            tenantContext.SaveChanges();
        }
    }

    /// <summary>Chunk 58b: one active "submittal awaiting feedback" rule (tenant-wide, or scoped to a job).</summary>
    private void SeedSubmittalRule(Guid tenantId, Guid? jobId = null)
    {
        using var tenantContext = TenantDataContextType.Create(_tenantOptionsById[tenantId], tenantId);
        tenantContext.AutomationRule.Add(new TenantEntity.AutomationRule
        {
            Name = $"submittal-{Guid.NewGuid():N}",
            TriggerKind = AutomationTriggerKindConstants.SubmittalAwaitingFeedback,
            JobId = jobId,
            IsActive = true,
        });
        tenantContext.SaveChanges();
    }

    private void SetFeedbackHours(Guid tenantId, int hours)
    {
        using var tenantContext = TenantDataContextType.Create(_tenantOptionsById[tenantId], tenantId);
        tenantContext.Company.Single().SubmittalFeedbackHours = hours;
        tenantContext.SaveChanges();
    }

    private Guid SeedSubmittalTicket(Guid tenantId, SubmittalStatusConstants status, double hoursAgo)
        => SeedSubmittalTicket(tenantId, status, hoursAgo, out _);

    /// <summary>A ticket (own candidate and job) with one submittal sent <paramref name="hoursAgo"/> hours before the real clock. Returns the ticket id.</summary>
    private Guid SeedSubmittalTicket(Guid tenantId, SubmittalStatusConstants status, double hoursAgo, out Guid jobId)
    {
        using var tenantContext = TenantDataContextType.Create(_tenantOptionsById[tenantId], tenantId);
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Nurse" };
        var job = new TenantEntity.Job { Title = "Staff Nurse", PipelineId = Guid.NewGuid() };
        tenantContext.Candidate.Add(candidate);
        tenantContext.Job.Add(job);
        var ticket = new TenantEntity.Ticket
        {
            Title = "t", CandidateId = candidate.Id, JobId = job.Id, CurrentStageId = Guid.NewGuid(), CurrentStageEnteredAt = DateTime.UtcNow, PortalToken = Guid.NewGuid().ToString("N"),
        };
        tenantContext.Ticket.Add(ticket);
        tenantContext.Submittal.Add(new TenantEntity.Submittal { TicketId = ticket.Id, SubmittedAt = DateTime.UtcNow.AddHours(-hoursAgo), SubmittedByUserId = Guid.NewGuid(), Status = status });
        tenantContext.SaveChanges();

        jobId = job.Id;
        return ticket.Id;
    }

    /// <summary>Chunk 54c: one active "assignment ending in N days" rule (tenant-wide, or scoped to a job).</summary>
    private void SeedEndingRule(Guid tenantId, int triggerDays, Guid? jobId = null)
    {
        using var tenantContext = TenantDataContextType.Create(_tenantOptionsById[tenantId], tenantId);
        tenantContext.AutomationRule.Add(new TenantEntity.AutomationRule
        {
            Name = $"ending-{Guid.NewGuid():N}",
            TriggerKind = AutomationTriggerKindConstants.AssignmentEndingInDays,
            TriggerDays = triggerDays,
            JobId = jobId,
            IsActive = true,
        });
        tenantContext.SaveChanges();
    }

    private Guid SeedEndingAssignment(Guid tenantId, int endsInDays, AssignmentStatusConstants? stored = null, int startedDaysAgo = 60)
        => SeedEndingAssignment(tenantId, endsInDays, out _, stored, startedDaysAgo);

    /// <summary>A hired ticket (own candidate and job) with an assignment that started <paramref name="startedDaysAgo"/> days ago and ends in <paramref name="endsInDays"/> days (real clock, like the poller). Returns the ticket id.</summary>
    private Guid SeedEndingAssignment(Guid tenantId, int endsInDays, out Guid jobId, AssignmentStatusConstants? stored = null, int startedDaysAgo = 60)
    {
        using var tenantContext = TenantDataContextType.Create(_tenantOptionsById[tenantId], tenantId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Nurse" };
        var job = new TenantEntity.Job { Title = "Staff Nurse", PipelineId = Guid.NewGuid() };
        tenantContext.Candidate.Add(candidate);
        tenantContext.Job.Add(job);
        var ticket = new TenantEntity.Ticket
        {
            Title = "t", CandidateId = candidate.Id, JobId = job.Id, CurrentStageId = Guid.NewGuid(), CurrentStageEnteredAt = DateTime.UtcNow, PortalToken = Guid.NewGuid().ToString("N"),
        };
        tenantContext.Ticket.Add(ticket);
        tenantContext.Assignment.Add(new TenantEntity.Assignment
        {
            TicketId = ticket.Id, CandidateId = candidate.Id, JobId = job.Id, StartDate = today.AddDays(-startedDaysAgo), EndDate = today.AddDays(endsInDays), Status = stored,
        });
        tenantContext.SaveChanges();

        jobId = job.Id;
        return ticket.Id;
    }

    /// <summary>Seeds one active DaysInStageAtLeast rule (TriggerDays, tenant-wide) and one
    /// ticket whose CurrentStageEnteredAt is <paramref name="staleDays"/> days ago -- eligible
    /// whenever staleDays &gt;= triggerDays, exactly PollTenant's own eligibility query
    /// (TIER0-CHUNK17-SPEC.md §5).</summary>
    private Guid SeedEligibleTicket(Guid tenantId, int triggerDays, int staleDays)
    {
        using var tenantContext = TenantDataContextType.Create(_tenantOptionsById[tenantId], tenantId);

        var rule = new TenantEntity.AutomationRule
        {
            Name = $"rule-{Guid.NewGuid():N}",
            TriggerKind = AutomationTriggerKindConstants.DaysInStageAtLeast,
            TriggerDays = triggerDays,
            IsActive = true,
        };
        tenantContext.AutomationRule.Add(rule);

        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = Guid.NewGuid() };
        tenantContext.Candidate.Add(candidate);
        tenantContext.Job.Add(job);

        var ticket = new TenantEntity.Ticket
        {
            Title = "t",
            CandidateId = candidate.Id,
            JobId = job.Id,
            CurrentStageId = Guid.NewGuid(),
            CurrentStageEnteredAt = DateTime.UtcNow.AddDays(-staleDays),
            PortalToken = Guid.NewGuid().ToString("N"),
        };
        tenantContext.Ticket.Add(ticket);

        tenantContext.SaveChanges();

        return ticket.Id;
    }

    /// <summary>The same minimal ServiceCollection shape DataContextInstaller/AuthInstaller wire
    /// up in RestApi (IUserContextService reading/driving TenantId, TenantDataContext resolved
    /// transiently off it, a scoped AdminDataContext) -- plus a recording
    /// IAutomationTriggerService and a recording IStaleCandidateAlertService standing in for the
    /// real ones, per this file's own doc comment.</summary>
    private IServiceScopeFactory BuildScopeFactory()
    {
        var services = new ServiceCollection();

        services.AddScoped<UserContextModel>();
        services.AddScoped<IUserContextService>(sp => sp.GetRequiredService<UserContextModel>());

        services.AddScoped(_ => AdminDataContextType.Create(_adminOptions));

        services.AddTransient(sp =>
        {
            var tenantId = sp.GetRequiredService<IUserContextService>().TenantId;
            return TenantDataContextType.Create(_tenantOptionsById[tenantId], tenantId);
        });

        services.AddScoped<IAutomationTriggerService>(_ => _triggerSpy);
        services.AddScoped<IStaleCandidateAlertService>(sp =>
            new RecordingStaleCandidateAlertService(sp.GetRequiredService<IUserContextService>(), _digestSpy));
        services.AddScoped<IRetentionPurgeService>(sp =>
            new RecordingRetentionPurgeService(sp.GetRequiredService<IUserContextService>(), _retentionPurgeSpy));

        services.AddScoped<IFeedbackReminderService>(sp =>
            new RecordingFeedbackReminderService(sp.GetRequiredService<IUserContextService>(), _feedbackSpy));

        services.AddSingleton<IDistributedLockService>(_distributedLock);

        services.AddScoped<IScheduledDigestService>(sp =>
            new RecordingScheduledDigestService(sp.GetRequiredService<IUserContextService>(), _weeklyDigestSpy));

        return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }

    private static IConfiguration BuildConfiguration()
        => new ConfigurationBuilder().Build();

    public void Dispose()
    {
        using var adminContext = AdminDataContextType.Create(_adminOptions);
        adminContext.Database.EnsureDeleted();

        foreach (var (tenantId, options) in _tenantOptionsById)
        {
            using var tenantContext = TenantDataContextType.Create(options, tenantId);
            tenantContext.Database.EnsureDeleted();
        }
    }

    /// <summary>Records every ticketId Fire was actually called for; throws instead of recording
    /// when the ticketId is one of <see cref="PoisonTicketIds"/>, simulating one tenant's Fire
    /// blowing up mid-poll (a broken connection string, a mid-migration schema, TIER0-CHUNK17-
    /// SPEC.md §5 item 3) without touching Fire's own real dedupe/batch-cap/condition logic --
    /// that's AutomationTriggerServiceTests' job, not this file's.</summary>
    private sealed class RecordingAutomationTriggerService : IAutomationTriggerService
    {
        public List<Guid> FiredTicketIds { get; } = [];

        public List<AutomationTriggerKindConstants> FiredKinds { get; } = [];

        public HashSet<Guid> PoisonTicketIds { get; } = [];

        public Task Fire(
            AutomationTriggerKindConstants kind,
            Guid? ticketId = null,
            Guid? candidateId = null,
            Guid? stageId = null,
            bool isAutomationOriginated = false)
        {
            if (ticketId != null && PoisonTicketIds.Contains(ticketId.Value))
                throw new InvalidOperationException("Simulated tenant failure (AutomationPollingBackgroundServiceTests).");

            if (ticketId != null)
            {
                FiredTicketIds.Add(ticketId.Value);
                FiredKinds.Add(kind);
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>Shared recording state behind <see cref="RecordingStaleCandidateAlertService"/> --
    /// a plain holder (not itself the DI-resolved instance) since a fresh
    /// RecordingStaleCandidateAlertService is constructed per scope (to capture that scope's own
    /// IUserContextService.TenantId), but every one of them must record into the same list this
    /// test method reads afterward.</summary>
    private sealed class DigestSpy
    {
        public List<Guid> CalledTenantIds { get; } = [];

        public HashSet<Guid> PoisonTenantIds { get; } = [];
    }

    /// <summary>Records the calling scope's own TenantId (read from the same IUserContextService
    /// PollSlaDigestForTenant itself set before resolving this) each time SendDigests is called;
    /// throws instead of recording when that TenantId is one of
    /// <see cref="DigestSpy.PoisonTenantIds"/>, simulating one tenant's SendDigests blowing up
    /// mid-tick -- the SLA-loop sibling of <see cref="RecordingAutomationTriggerService"/>
    /// above.</summary>
    private sealed class RecordingStaleCandidateAlertService(IUserContextService userContext, DigestSpy spy) : IStaleCandidateAlertService
    {
        public Task SendDigests()
        {
            var tenantId = userContext.TenantId;

            if (spy.PoisonTenantIds.Contains(tenantId))
                throw new InvalidOperationException("Simulated tenant failure (AutomationPollingBackgroundServiceTests).");

            spy.CalledTenantIds.Add(tenantId);
            return Task.CompletedTask;
        }
    }

    /// <summary>The third loop's own sibling of <see cref="DigestSpy"/> -- shared recording state
    /// behind <see cref="RecordingRetentionPurgeService"/>, for the same reason (a fresh instance
    /// is constructed per scope, to capture that scope's own IUserContextService.TenantId, but
    /// every one of them must record into the same list this test method reads
    /// afterward).</summary>
    private sealed class RetentionPurgeSpy
    {
        public List<Guid> CalledTenantIds { get; } = [];

        /// <summary>Chunk 57a: tenants whose retired-client-contact sweep ran.</summary>
        public List<Guid> ContactSweepTenantIds { get; } = [];

        public HashSet<Guid> PoisonTenantIds { get; } = [];
    }

    /// <summary>Records the calling scope's own TenantId each time PurgeEligibleTickets is
    /// called; throws instead of recording when that TenantId is one of
    /// <see cref="RetentionPurgeSpy.PoisonTenantIds"/>, simulating one tenant's purge sweep
    /// blowing up mid-tick -- the third loop's own sibling of
    /// <see cref="RecordingStaleCandidateAlertService"/> above. Deliberately does NOT exercise
    /// RetentionPurgeService's own real per-ticket logic (the FK-Restrict-override finding, the
    /// terminal-stage/anchor computation, the LegalHold check, etc.) -- that is
    /// RetentionPurgeServiceTests.cs's job; this file's own boundary is exactly where
    /// AutomationCallSiteTests/PollSlaDigestsOnce's own recording spies already draw
    /// theirs.</summary>
    private sealed class RecordingRetentionPurgeService(IUserContextService userContext, RetentionPurgeSpy spy) : IRetentionPurgeService
    {
        public Task PurgeEligibleTickets()
        {
            var tenantId = userContext.TenantId;

            if (spy.PoisonTenantIds.Contains(tenantId))
                throw new InvalidOperationException("Simulated tenant failure (AutomationPollingBackgroundServiceTests).");

            spy.CalledTenantIds.Add(tenantId);
            return Task.CompletedTask;
        }

        public Task PurgeRetiredClientContacts()
        {
            spy.ContactSweepTenantIds.Add(userContext.TenantId);
            return Task.CompletedTask;
        }
    }

    private sealed class FeedbackSpy
    {
        public List<Guid> CalledTenantIds { get; } = [];

        public HashSet<Guid> PoisonTenantIds { get; } = [];
    }

    /// <summary>Records the calling scope's TenantId each time SendReminders is called; throws instead for a poisoned tenant.</summary>
    private sealed class RecordingFeedbackReminderService(IUserContextService userContext, FeedbackSpy spy) : IFeedbackReminderService
    {
        public Task<int> SendReminders() => SendReminders(DateTime.UtcNow);

        public Task<int> SendReminders(DateTime nowUtc)
        {
            var tenantId = userContext.TenantId;

            if (spy.PoisonTenantIds.Contains(tenantId))
                throw new InvalidOperationException("Simulated tenant failure (AutomationPollingBackgroundServiceTests).");

            spy.CalledTenantIds.Add(tenantId);
            return Task.FromResult(0);
        }
    }

    /// <summary>Chunk 63d: records the calling scope's TenantId each time SendDue is called; throws instead for a poisoned tenant. The other members are never called by the loop.</summary>
    private sealed class RecordingScheduledDigestService(IUserContextService userContext, FeedbackSpy spy) : IScheduledDigestService
    {
        public Task<int> SendDue() => SendDue(DateTime.UtcNow);

        public Task<int> SendDue(DateTime nowUtc)
        {
            var tenantId = userContext.TenantId;

            if (spy.PoisonTenantIds.Contains(tenantId))
                throw new InvalidOperationException("Simulated tenant failure (AutomationPollingBackgroundServiceTests).");

            spy.CalledTenantIds.Add(tenantId);
            return Task.FromResult(0);
        }

        public Task<ListItemsModel<Nullref.HireHub.Services.Core.Features.ScheduledDigest.Models.ScheduledDigestModel>> ListMine() => throw new NotSupportedException();
        public Task<Nullref.HireHub.Services.Core.Features.ScheduledDigest.Models.DigestOptionsModel> GetOptions() => throw new NotSupportedException();
        public Task<Nullref.HireHub.Services.Core.Features.ScheduledDigest.Models.ScheduledDigestModel> Create(Nullref.HireHub.Services.Core.Features.ScheduledDigest.Models.SaveScheduledDigestModel model) => throw new NotSupportedException();
        public Task<Nullref.HireHub.Services.Core.Features.ScheduledDigest.Models.ScheduledDigestModel> Update(Guid id, Nullref.HireHub.Services.Core.Features.ScheduledDigest.Models.SaveScheduledDigestModel model) => throw new NotSupportedException();
        public Task Delete(Guid id) => throw new NotSupportedException();
        public Task<Nullref.HireHub.Services.Core.Features.ScheduledDigest.Models.DigestSendResultModel> SendNow(Guid id) => throw new NotSupportedException();
    }
}
