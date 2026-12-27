using Nullref.HireHub.Services.Core.Features.Automation.Services;
using Nullref.HireHub.Services.Core.Features.Automation.Utilities;
using Nullref.HireHub.Services.Core.Features.Feedback.Services;
using Nullref.HireHub.Services.Core.Features.RecordKeeping.Services;
using Nullref.HireHub.Services.Core.Features.DistributedLock.Services;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Services;
using Nullref.HireHub.Services.Core.Features.Sla.Services;
using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.BackgroundServices;

/// <summary>
/// TIER0-CHUNK17-SPEC.md §5 -- the polling half of the DaysInStageAtLeast trigger kind. Every
/// other trigger kind (TicketEnteredStage/TicketCreated/CandidateCreated/TagApplied) fires
/// synchronously from the event that caused it (the four IAutomationTriggerService.Fire call
/// sites in TicketService/CandidateService, Session 2 of this chunk); "N days have now passed
/// since this ticket entered its current stage" has no such event to hang off of, so something
/// has to periodically ask the question instead. This is that something -- this codebase's
/// first <see cref="BackgroundService"/>/<c>AddHostedService</c> registration (RestApi/Program.cs),
/// flagged in RestApi/AGENTS.md per the spec's own §11 instruction.
///
/// No new package (Hangfire/Quartz/etc.) -- a bare <see cref="PeriodicTimer"/> is the whole
/// scheduling mechanism, per the spec's own Decision 6 reasoning: at this codebase's SMB tenant
/// scale (ROADMAP.md), a single-process, single-timer poll is proportionate; a real scheduler is
/// a later optimization to make once that scale assumption stops holding, not before.
///
/// TIER0-CHUNK18-SPEC.md §6 adds a second, independent <see cref="PeriodicTimer"/> loop
/// (<see cref="RunSlaDigestLoop"/>/<see cref="PollSlaDigestsOnce"/>/
/// <see cref="PollSlaDigestForTenant"/>) alongside the original automation-poll loop (renamed to
/// <see cref="RunAutomationPollLoop"/> for that split, unchanged otherwise), run concurrently via
/// <c>Task.WhenAll</c> in <see cref="ExecuteAsync"/>. The SLA loop does not call
/// <see cref="PollTenant"/> and does not check Company.AutomationsEnabled at all -- it only opens
/// its own scope per tenant and calls <see cref="IStaleCandidateAlertService.SendDigests"/>, which
/// owns its own, independent Company.SlaAlertingEnabled gate (TIER0-CHUNK18-SPEC.md §0 Decision
/// 16). The two loops are deliberately never nested inside one another.
///
/// TIER0-CHUNK21-SPEC.md §9 adds a third, independent <see cref="PeriodicTimer"/> loop
/// (<see cref="RunRetentionPurgeLoop"/>/<see cref="PollRetentionPurgeOnce"/>/
/// <see cref="PollRetentionPurgeForTenant"/>), run concurrently with the other two via the same
/// <c>Task.WhenAll</c> in <see cref="ExecuteAsync"/>. Like the SLA loop, it does not call
/// <see cref="PollTenant"/> and does not check any Company flag of its own here -- it only opens
/// its own scope per tenant and calls <see cref="IRetentionPurgeService.PurgeEligibleTickets"/>,
/// which owns its own, independent Company.RetentionPurgeEnabled gate (same "the flag lives in
/// the service" shape Decision 16 already established). This is the loop that ends in an actual,
/// permanent row deletion -- the one place in this whole codebase that does. All three loops are
/// deliberately never nested inside one another.
///
/// DI-lifetime note (the one genuinely tricky part of this class): <c>AddHostedService</c>
/// registers this class itself as a SINGLETON, constructed once for the app's whole lifetime --
/// but every dependency it needs to do real work (<see cref="AdminDataContextType"/>,
/// <see cref="TenantDataContextType"/>, <see cref="IUserContextService"/>,
/// <see cref="IAutomationTriggerService"/> and everything IAutomationTriggerService itself
/// depends on) is registered scoped or transient, per CONVENTIONS.md §4/DataContextInstaller --
/// resolving any of them directly from this singleton's own constructor-injected
/// <see cref="IServiceProvider"/> would either fail outright or, worse, silently hand back one
/// shared instance reused (and mutated -- TenantId included) across every tenant for the rest of
/// the process's life. The fix is the standard ASP.NET Core one: never resolve scoped services
/// from the singleton itself -- take only <see cref="IServiceScopeFactory"/> (itself singleton-
/// safe) as a constructor dependency, and open a fresh <see cref="IServiceScope"/> per unit of
/// work instead (one for the admin-side tenant listing, then one MORE per tenant polled, exactly
/// mirroring how a real HTTP request gets its own scope). Within a given tenant's scope, setting
/// <see cref="IUserContextService.TenantId"/> before resolving anything else reproduces exactly
/// what <c>TenantIdContextMiddleware</c> already does per request (RestApi/Middleware) -- the
/// scoped <see cref="TenantDataContextType"/> registration (DataContextInstaller) reads that
/// same property to pick the tenant's own Postgres role/schema, so this needs no new
/// registration of its own; it reuses the exact tenantOptionsFactory-backed mechanism
/// TenantProvisioningService's own doc comment describes, just reached through the normal
/// scoped-DI path rather than by calling the factory delegate directly, since a full
/// IAutomationTriggerService (ServiceBase → ITicketFilterEvaluator →
/// IAutomationActionExecutionService → ITicketEmailService/IServiceProvider, Session 2) is a
/// real object graph this class has no business constructing by hand.
///
/// <see cref="PollOnce"/>, <see cref="PollSlaDigestsOnce"/>/<see cref="PollSlaDigestForTenant"/>, and
/// <see cref="PollRetentionPurgeOnce"/>/<see cref="PollRetentionPurgeForTenant"/>
/// are <c>internal</c> rather than <c>private</c> specifically so Services.Core.Tests (which
/// already references this project for CheckPermissionFilter/HasPermissionAttribute,
/// RestApi/Nullref.HireHub.RestApi.csproj's own InternalsVisibleTo) can drive a poll tick directly
/// against a hand-built IServiceScopeFactory, without waiting on the PeriodicTimer -- see
/// AutomationPollingBackgroundServiceTests. <see cref="PollTenant"/> itself is <c>private</c> (not
/// <c>internal</c>, despite this class's own historical doc comment once claiming otherwise --
/// corrected here; TIER0-CHUNK18-SPEC.md Session 0 §2 item 4) -- nothing outside this class calls
/// it directly, including the new SLA loop, which mirrors its tenant-iteration SHAPE without
/// reusing it.
/// </summary>
public class AutomationPollingBackgroundService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<AutomationPollingBackgroundService> logger)
    : BackgroundService
{
    // BackgroundService.ExecuteAsync is a framework member being overridden — the one explicit
    // exception CONVENTIONS.md Amendment A1 carves out for its own "no Async suffix" rule.
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The five loops run concurrently and independently -- one tenant's automation poll
        // tick, its SLA digest tick, its retention-purge tick, its feedback-reminder tick and its weekly-digest tick never wait on, or get skipped
        // by, one another.
        await Task.WhenAll(
            RunAutomationPollLoop(stoppingToken),
            RunSlaDigestLoop(stoppingToken),
            RunRetentionPurgeLoop(stoppingToken),
            RunFeedbackReminderLoop(stoppingToken),
            RunWeeklyDigestLoop(stoppingToken));
    }

    /// <summary>The original TIER0-CHUNK17-SPEC.md §5 loop, unchanged except for being pulled out
    /// of ExecuteAsync so it can run alongside <see cref="RunSlaDigestLoop"/>.</summary>
    private async Task RunAutomationPollLoop(CancellationToken stoppingToken)
    {
        // "AutomationPollingIntervalMinutes" follows the existing "EmailOutboxPath"/
        // "ResumeStoragePath" config-key precedent, but defaults to 15 rather than fail-fast —
        // unlike those two (a missing storage path is a real misconfiguration with no safe
        // default), a missing polling interval has an obviously safe default, and failing the
        // whole API's startup over it would be disproportionate.
        var intervalMinutes = configuration.GetValue("AutomationPollingIntervalMinutes", 15);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(intervalMinutes));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await PollOnce(stoppingToken);
        }
    }

    /// <summary>TIER0-CHUNK18-SPEC.md §6 -- the SLA-digest loop, independent of
    /// <see cref="RunAutomationPollLoop"/> in every respect: its own configured interval
    /// ("SlaDigestIntervalMinutes", default once a day), its own <see cref="PeriodicTimer"/>, and
    /// no shared state with the automation loop at all.</summary>
    private async Task RunSlaDigestLoop(CancellationToken stoppingToken)
    {
        var intervalMinutes = configuration.GetValue("SlaDigestIntervalMinutes", 1440);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(intervalMinutes));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await PollSlaDigestsOnce(stoppingToken);
        }
    }

    /// <summary>TIER0-CHUNK21-SPEC.md §9 -- the retention-purge loop, independent of
    /// <see cref="RunAutomationPollLoop"/>/<see cref="RunSlaDigestLoop"/> in every respect: its
    /// own configured interval ("RetentionPurgeIntervalMinutes", default once a day -- the same
    /// fixed-PeriodicTimer proportionality reasoning TIER0-CHUNK18-SPEC.md §0 Decision 8 already
    /// used for the SLA digest), its own <see cref="PeriodicTimer"/>, and no shared state with
    /// either other loop at all. This is the one loop in this class whose own tick ends in an
    /// actual, permanent row deletion once a tenant has opted in -- extra care applies here more
    /// than to either sibling loop.</summary>
    private async Task RunRetentionPurgeLoop(CancellationToken stoppingToken)
    {
        var intervalMinutes = configuration.GetValue("RetentionPurgeIntervalMinutes", 1440);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(intervalMinutes));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await PollRetentionPurgeOnce(stoppingToken);
        }
    }

    /// <summary>Chunk 50a -- the overdue-interview-feedback reminder loop, independent of the other three in every respect: its
    /// own interval ("FeedbackReminderIntervalMinutes", default hourly, since reminders are due N hours after an interview ends
    /// and a day-long tick would delay them by up to a day), its own <see cref="PeriodicTimer"/>, no shared state. This class is
    /// registered in RestApi ONLY (never IntegrationApi) and there is no distributed lock, so run exactly one RestApi instance,
    /// or give all but one of them a huge interval; the FeedbackReminder unique index stops a second instance from
    /// double-sending a reminder that is already recorded, but two instances racing the same tick can still both try.</summary>
    private async Task RunFeedbackReminderLoop(CancellationToken stoppingToken)
    {
        var intervalMinutes = configuration.GetValue("FeedbackReminderIntervalMinutes", 60);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, intervalMinutes)));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await PollFeedbackRemindersOnce(stoppingToken);
        }
    }

    /// <summary>Chunk 63d -- the weekly-digest loop (people's own "every Monday at 8, send me my numbers" schedules), independent of the other four in every respect: its own interval
    /// ("WeeklyDigestIntervalMinutes", default 15, because a digest is due from an hour o'clock and a longer tick would send it up to that much late; the slot rule keeps it once a week however often this ticks), its own
    /// <see cref="PeriodicTimer"/>, no shared state. Several RestApi instances may run it: each tenant's tick is guarded by a Postgres advisory lock (<see cref="IDistributedLockService"/>, <see cref="WeeklyDigestLockName"/>) so only one instance sends that tenant's digests per tick; the slot (LastSlotStartUtc, claimed before the send) is still the once-a-week idempotence, the lock only stops two instances racing the same tick.</summary>
    private async Task RunWeeklyDigestLoop(CancellationToken stoppingToken)
    {
        var intervalMinutes = configuration.GetValue("WeeklyDigestIntervalMinutes", 15);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, intervalMinutes)));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await PollWeeklyDigestsOnce(stoppingToken);
        }
    }

    /// <summary>One full tick: every provisioned tenant, in sequence (no parallelism this cut —
    /// see this class's own doc comment). One tenant's failure (a broken connection string, a
    /// mid-migration schema, any unexpected exception) is caught and logged here so it can never
    /// stop the remaining tenants in the same tick from being polled — the same partial-failure
    /// principle BulkMoveStage/TransitionEffectExecutionService.Execute already apply at a
    /// smaller scale (TIER0-CHUNK17-SPEC.md §5).</summary>
    internal async Task PollOnce(CancellationToken cancellationToken)
    {
        List<Guid> tenantIds;
        using (var adminScope = scopeFactory.CreateScope())
        {
            var adminContext = adminScope.ServiceProvider.GetRequiredService<AdminDataContextType>();
            tenantIds = await adminContext.Tenant.AsNoTracking()
                .Where(x => x.IsCreated && !x.HasCreationError)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
        }

        foreach (var tenantId in tenantIds)
        {
            try
            {
                await PollTenant(tenantId, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "AutomationPollingBackgroundService.PollOnce: unexpected failure polling tenant {TenantId}; continuing with the remaining tenants.",
                    tenantId);
            }
        }
    }

    /// <summary>One tenant's share of a tick, run in its own fresh IServiceScope (see this
    /// class's own doc comment for why). Skips entirely, before ever loading a rule or a ticket,
    /// when Company.AutomationsEnabled is false (TIER0-CHUNK17-SPEC.md §0 Decision 15b) — every
    /// tenant sees zero automation behavior, including zero polling work, until it opts in.
    /// Queries eligible tickets itself (CurrentStageEnteredAt past the rule's own TriggerDays
    /// threshold, honoring the rule's optional JobId scope) and calls
    /// IAutomationTriggerService.Fire(DaysInStageAtLeast, ticketId: ...) once per eligible
    /// ticket — Fire itself applies the re-entrant dedupe check (§0 Decision 7) and the batch
    /// cap (§0 Decision 15a) against that same eligible set, so this method does not duplicate
    /// either concern (confirmed against AutomationTriggerService.FireOne's real implementation,
    /// Session 2).</summary>
    private async Task PollTenant(Guid tenantId, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();

        // Reproduces exactly what TenantIdContextMiddleware does per HTTP request — everything
        // resolved from this scope from here on (TenantDataContextType, and transitively
        // IAutomationTriggerService's own IServiceConfiguration) reads this same value.
        var userContext = scope.ServiceProvider.GetRequiredService<IUserContextService>();
        userContext.TenantId = tenantId;

        var tenantContext = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();

        var company = await tenantContext.Company.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (company?.AutomationsEnabled != true) return;

        var rules = await tenantContext.AutomationRule.AsNoTracking()
            .Where(x => x.IsActive && x.TriggerKind == AutomationTriggerKindConstants.DaysInStageAtLeast)
            .ToListAsync(cancellationToken);

        // Chunk 54c: the second time-based kind, "assignment ending in N days".
        var endingRules = await tenantContext.AutomationRule.AsNoTracking()
            .Where(x => x.IsActive && x.TriggerKind == AutomationTriggerKindConstants.AssignmentEndingInDays)
            .ToListAsync(cancellationToken);

        // Chunk 58b: the third, "a submittal has had no answer from the client for longer than the company's feedback window".
        var submittalRules = await tenantContext.AutomationRule.AsNoTracking()
            .Where(x => x.IsActive && x.TriggerKind == AutomationTriggerKindConstants.SubmittalAwaitingFeedback)
            .ToListAsync(cancellationToken);

        if (rules.Count == 0 && endingRules.Count == 0 && submittalRules.Count == 0) return;

        var triggerService = scope.ServiceProvider.GetRequiredService<IAutomationTriggerService>();

        foreach (var rule in rules)
        {
            // TriggerDays is only meaningful for DaysInStageAtLeast (AutomationRule's own doc
            // comment) but is nullable on the entity — an active DaysInStageAtLeast rule with no
            // threshold configured has nothing to evaluate against and is skipped rather than
            // treated as "always eligible."
            if (rule.TriggerDays == null) continue;

            var thresholdUtc = DateTime.UtcNow.AddDays(-rule.TriggerDays.Value);
            var ticketIds = await tenantContext.Ticket.AsNoTracking()
                .Where(x => x.CurrentStageEnteredAt <= thresholdUtc)
                .Where(x => rule.JobId == null || x.JobId == rule.JobId)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);

            foreach (var ticketId in ticketIds)
            {
                await triggerService.Fire(AutomationTriggerKindConstants.DaysInStageAtLeast, ticketId: ticketId);
            }
        }

        // Chunk 54c: for each "assignment ending in N days" rule, every hired ticket whose Active assignment has at most N days left
        // (AssignmentEndingTrigger is the one definition, shared with the trigger service's batch cap). Fire itself fires a rule once per
        // ticket, so a tick that finds the same assignment again does nothing. The rule's JobId scope is applied here and again in Fire.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var rule in endingRules)
        {
            if (rule.TriggerDays == null) continue;

            var endingTicketIds = await AssignmentEndingTrigger.EligibleTicketIds(tenantContext, rule.TriggerDays.Value, rule.JobId, today)
                .ToListAsync(cancellationToken);

            foreach (var ticketId in endingTicketIds)
            {
                await triggerService.Fire(AutomationTriggerKindConstants.AssignmentEndingInDays, ticketId: ticketId);
            }
        }

        // Chunk 58b: for each "submittal awaiting feedback" rule, every ticket with a waiting submittal older than Company.SubmittalFeedbackHours
        // (SubmittalAwaitingTrigger is the one definition, shared with the trigger service). Fire itself fires a rule once per submittal, so a tick
        // that finds the same one again does nothing. The rule's JobId scope is applied here and again in Fire.
        if (submittalRules.Count > 0)
        {
            var feedbackHours = await SubmittalQueries.FeedbackHours(tenantContext);
            var now = DateTime.UtcNow;
            foreach (var rule in submittalRules)
            {
                var lateTicketIds = await SubmittalAwaitingTrigger.EligibleTicketIds(tenantContext, feedbackHours, rule.JobId, now)
                    .ToListAsync(cancellationToken);

                foreach (var ticketId in lateTicketIds)
                {
                    await triggerService.Fire(AutomationTriggerKindConstants.SubmittalAwaitingFeedback, ticketId: ticketId);
                }
            }
        }
    }

    /// <summary>TIER0-CHUNK18-SPEC.md §6 -- one full SLA-digest tick, mirroring
    /// <see cref="PollOnce"/>'s own tenant-listing/per-tenant-try-catch shape exactly: every
    /// provisioned tenant, in sequence, one tenant's failure caught/logged here so it never stops
    /// the remaining tenants in the same tick.</summary>
    internal async Task PollSlaDigestsOnce(CancellationToken cancellationToken)
    {
        List<Guid> tenantIds;
        using (var adminScope = scopeFactory.CreateScope())
        {
            var adminContext = adminScope.ServiceProvider.GetRequiredService<AdminDataContextType>();
            tenantIds = await adminContext.Tenant.AsNoTracking()
                .Where(x => x.IsCreated && !x.HasCreationError)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
        }

        foreach (var tenantId in tenantIds)
        {
            try
            {
                await PollSlaDigestForTenant(tenantId, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "AutomationPollingBackgroundService.PollSlaDigestsOnce: unexpected failure sending SLA digests for tenant {TenantId}; continuing with the remaining tenants.",
                    tenantId);
            }
        }
    }

    /// <summary>One tenant's share of an SLA-digest tick, run in its own fresh IServiceScope —
    /// same reasoning as <see cref="PollTenant"/>. Deliberately has NO Company.AutomationsEnabled
    /// (or SlaAlertingEnabled) check of its own (TIER0-CHUNK18-SPEC.md §0 Decision 16): every
    /// provisioned tenant gets IStaleCandidateAlertService.SendDigests() called unconditionally,
    /// and SendDigests itself is the single place that decides whether this tenant actually gets
    /// a digest. Nesting either flag check here, or reusing PollTenant's own
    /// Company.AutomationsEnabled short-circuit, would wrongly couple the two independently-
    /// toggleable features.</summary>
    internal async Task PollSlaDigestForTenant(Guid tenantId, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();

        var userContext = scope.ServiceProvider.GetRequiredService<IUserContextService>();
        userContext.TenantId = tenantId;

        await scope.ServiceProvider.GetRequiredService<IStaleCandidateAlertService>().SendDigests();
    }

    /// <summary>TIER0-CHUNK21-SPEC.md §9 -- one full retention-purge tick, mirroring
    /// <see cref="PollSlaDigestsOnce"/>'s own tenant-listing/per-tenant-try-catch shape exactly:
    /// every provisioned tenant, in sequence, one tenant's failure caught/logged here so it never
    /// stops the remaining tenants in the same tick from being swept.</summary>
    internal async Task PollRetentionPurgeOnce(CancellationToken cancellationToken)
    {
        List<Guid> tenantIds;
        using (var adminScope = scopeFactory.CreateScope())
        {
            var adminContext = adminScope.ServiceProvider.GetRequiredService<AdminDataContextType>();
            tenantIds = await adminContext.Tenant.AsNoTracking()
                .Where(x => x.IsCreated && !x.HasCreationError)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
        }

        foreach (var tenantId in tenantIds)
        {
            try
            {
                await PollRetentionPurgeForTenant(tenantId, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "AutomationPollingBackgroundService.PollRetentionPurgeOnce: unexpected failure purging retention-eligible tickets for tenant {TenantId}; continuing with the remaining tenants.",
                    tenantId);
            }
        }
    }

    /// <summary>One tenant's share of a retention-purge tick, run in its own fresh
    /// IServiceScope -- same reasoning as <see cref="PollTenant"/>/<see
    /// cref="PollSlaDigestForTenant"/>. Deliberately has NO Company.RetentionPurgeEnabled check
    /// of its own (TIER0-CHUNK21-SPEC.md §0 Decision 14 -- the same "the flag lives in the
    /// service" shape Decision 16 already established for SlaAlertingEnabled): every provisioned
    /// tenant gets IRetentionPurgeService.PurgeEligibleTickets() called unconditionally, and
    /// PurgeEligibleTickets itself is the single place that decides whether this tenant's purge
    /// actually removes anything.</summary>
    internal async Task PollRetentionPurgeForTenant(Guid tenantId, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();

        var userContext = scope.ServiceProvider.GetRequiredService<IUserContextService>();
        userContext.TenantId = tenantId;

        var retentionPurge = scope.ServiceProvider.GetRequiredService<IRetentionPurgeService>();
        await retentionPurge.PurgeEligibleTickets();
        // Chunk 57a guardrail 8: retired client contacts, same gates and period, its own failure isolation.
        await retentionPurge.PurgeRetiredClientContacts();
    }

    /// <summary>Chunk 50a -- one full feedback-reminder tick, mirroring <see cref="PollSlaDigestsOnce"/>'s tenant-listing/per-tenant-
    /// try-catch shape: every provisioned tenant, in sequence; one tenant's failure is caught and logged so it never stops the
    /// remaining tenants.</summary>
    internal async Task PollFeedbackRemindersOnce(CancellationToken cancellationToken)
    {
        List<Guid> tenantIds;
        using (var adminScope = scopeFactory.CreateScope())
        {
            var adminContext = adminScope.ServiceProvider.GetRequiredService<AdminDataContextType>();
            tenantIds = await adminContext.Tenant.AsNoTracking()
                .Where(x => x.IsCreated && !x.HasCreationError)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
        }

        foreach (var tenantId in tenantIds)
        {
            try
            {
                await PollFeedbackRemindersForTenant(tenantId, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "AutomationPollingBackgroundService.PollFeedbackRemindersOnce: unexpected failure sending feedback reminders for tenant {TenantId}; continuing with the remaining tenants.",
                    tenantId);
            }
        }
    }

    /// <summary>Chunk 63d -- one full weekly-digest tick, mirroring <see cref="PollFeedbackRemindersOnce"/>'s tenant-listing/per-tenant-try-catch shape: every provisioned tenant, in sequence; one tenant's failure is caught and logged so it never
    /// stops the remaining tenants.</summary>
    internal async Task PollWeeklyDigestsOnce(CancellationToken cancellationToken)
    {
        List<Guid> tenantIds;
        using (var adminScope = scopeFactory.CreateScope())
        {
            var adminContext = adminScope.ServiceProvider.GetRequiredService<AdminDataContextType>();
            tenantIds = await adminContext.Tenant.AsNoTracking()
                .Where(x => x.IsCreated && !x.HasCreationError)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
        }

        foreach (var tenantId in tenantIds)
        {
            try
            {
                await PollWeeklyDigestsForTenant(tenantId, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "AutomationPollingBackgroundService.PollWeeklyDigestsOnce: unexpected failure sending weekly digests for tenant {TenantId}; continuing with the remaining tenants.",
                    tenantId);
            }
        }
    }

    /// <summary>One tenant's share of a weekly-digest tick, in its own fresh IServiceScope. No Company flag: the schedules are the opt-in, and IScheduledDigestService.SendDue decides which are due. It builds each digest as the owner
    /// (switching the scope's user for the length of one digest), which is why it needs a scope of its own.</summary>
    internal async Task PollWeeklyDigestsForTenant(Guid tenantId, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();

        var userContext = scope.ServiceProvider.GetRequiredService<IUserContextService>();
        userContext.TenantId = tenantId;

        // Held for the whole of this tenant's SendDue. An instance that does not get it skips the tenant silently: another instance is sending.
        var distributedLock = scope.ServiceProvider.GetRequiredService<IDistributedLockService>();
        await using var lease = await distributedLock.TryAcquire(WeeklyDigestLockName(tenantId), cancellationToken);
        if (lease == null)
        {
            logger.LogDebug("AutomationPollingBackgroundService.PollWeeklyDigestsForTenant: another instance holds the weekly-digest lock for tenant {TenantId}; skipping.", tenantId);
            return;
        }

        await scope.ServiceProvider.GetRequiredService<IScheduledDigestService>().SendDue();
    }

    /// <summary>The lock name for one tenant's weekly-digest send. The Postgres implementation hashes it to the int64 advisory-lock key.</summary>
    internal static string WeeklyDigestLockName(Guid tenantId) => "weekly-digest:" + tenantId.ToString("D");

    /// <summary>One tenant's share of a feedback-reminder tick, in its own fresh IServiceScope. Like the SLA and retention steps it
    /// has NO Company flag check of its own: IFeedbackReminderService.SendReminders owns Company.FeedbackRemindersEnabled.</summary>
    internal async Task PollFeedbackRemindersForTenant(Guid tenantId, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();

        var userContext = scope.ServiceProvider.GetRequiredService<IUserContextService>();
        userContext.TenantId = tenantId;

        await scope.ServiceProvider.GetRequiredService<IFeedbackReminderService>().SendReminders();
    }
}
