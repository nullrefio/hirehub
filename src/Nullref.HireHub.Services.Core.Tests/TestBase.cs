using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Automation.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Demographic.Services;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.RecordKeeping.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Features.UserAccount.Models;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using Nullref.HireHub.Services.Core.Features.Workflow.Services;
using Nullref.HireHub.Services.Core.Filtering;
using Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Email.Services;
using Nullref.HireHub.Services.Models;
using DemographicDataContextType = Nullref.HireHub.DataStorage.DemographicDataContext.DemographicDataContext;

namespace Nullref.HireHub.Services.Core.Tests;

/// <summary>
/// Base class for every Services.Core test. Mirrors the shape of northwindtherapy's TestBase
/// (C:\code\reference-app\src\Nullref.Reference.DataStorage.Services.Core.Tests\TestBase.cs)
/// adapted for HireHub's two-database (Admin + per-tenant schema) shape: this base builds two
/// named EF Core InMemory databases (one per context) up front. ServiceConfiguration (the
/// IServiceConfiguration backing every ServiceBase-derived service under test) only opens the
/// TenantDataContextType from these; the AdminDataContextType is separate — AdminServiceBase and
/// UserAccountService each take it as their own constructor dependency now, so tests hand it in
/// explicitly too (see GetAdminService/OpenAdminContext) rather than through serviceConfiguration.
/// Both options point at the same dbName suffix, so every context opened from either — however
/// it's constructed — reads/writes the same in-memory data.
///
/// There is no HireHub MockData project (unlike northwindtherapy) to seed realistic demo data, so
/// this base seeds only what every test needs: the Permission catalog + default Roles
/// (TenantSeedDataService — the same seeding a real tenant gets at signup). Anything beyond
/// that (a Candidate, a Job, a Ticket, a second UserAccount) is arranged by the test itself.
/// </summary>
public abstract class TestBase : IDisposable
{
    protected readonly Guid TenantId = Guid.NewGuid();
    protected readonly DbContextOptions<TenantDataContextType> TenantOptions;
    protected readonly DbContextOptions<AdminDataContextType> AdminOptions;
    protected readonly DbContextOptions<DemographicDataContextType> DemographicOptions;
    protected readonly UserContextModel userContext = new();
    protected readonly IServiceConfiguration serviceConfiguration;

    /// <summary>The "Admin" role seeded for TenantId by TenantSeedDataService — has every
    /// PermissionConstants value.</summary>
    protected Guid AdminRoleId { get; }

    /// <summary>The "Recruiter" role seeded for TenantId — a realistic subset of permissions.</summary>
    protected Guid RecruiterRoleId { get; }

    private bool _disposed;

    /// <summary>Lets one test class change how the tenant in-memory database is built, for EVERY context it opens (a service replaced through
    /// <c>ReplaceService</c> gets its own internal service provider, and with it its own in-memory store, so it cannot be bolted on to a context
    /// later). Runs from this base constructor: an override must not read its own fields. BoardSignalsQueryCountTests uses it to count queries.</summary>
    protected virtual void ConfigureTenantOptions(DbContextOptionsBuilder<TenantDataContextType> builder)
    {
    }

    /// <summary>The InMemory provider does not generate the AuditEntry identity (Postgres does): assign the next sequence number.</summary>
    private sealed class AuditSequenceInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            Assign(eventData.Context);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Assign(eventData.Context);
            return ValueTask.FromResult(result);
        }

        private static void Assign(DbContext? context)
        {
            if (context == null)
                return;
            var added = context.ChangeTracker.Entries<Nullref.HireHub.DataStorage.TenantDataContext.Entity.AuditEntry>()
                .Where(x => x.State == EntityState.Added && (long)x.Property("SequenceNumber").CurrentValue! == 0)
                .ToList();
            if (added.Count == 0)
                return;
            var next = (context.Set<Nullref.HireHub.DataStorage.TenantDataContext.Entity.AuditEntry>().AsNoTracking().Max(x => (long?)x.SequenceNumber) ?? 0) + 1;
            foreach (var entry in added)
                entry.Property("SequenceNumber").CurrentValue = next++;
        }
    }

    protected TestBase()
    {
        var dbName = Guid.NewGuid().ToString("N");

        var tenantOptionsBuilder = new DbContextOptionsBuilder<TenantDataContextType>()
            .UseInMemoryDatabase($"tenant-{dbName}")
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning));
        tenantOptionsBuilder.AddInterceptors(new AuditSequenceInterceptor());
        ConfigureTenantOptions(tenantOptionsBuilder);
        TenantOptions = tenantOptionsBuilder.Options;

        AdminOptions = new DbContextOptionsBuilder<AdminDataContextType>()
            .UseInMemoryDatabase($"admin-{dbName}")
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        DemographicOptions = new DbContextOptionsBuilder<DemographicDataContextType>()
            .UseInMemoryDatabase($"demographic-{dbName}")
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        userContext.TenantId = TenantId;

        serviceConfiguration = new ServiceConfiguration(TenantDataContextType.Create(TenantOptions, TenantId), NullLoggerFactory.Instance, userContext);

        using (var seedContext = TenantDataContextType.Create(TenantOptions, TenantId))
        {
            seedContext.Database.EnsureCreated();
            new TenantSeedDataService().Seed(seedContext).GetAwaiter().GetResult();
            // The seed persists the default workflow of the default pipeline. Tests arrange their own pipelines and stages and
            // move tickets between them freely, so start from zero rows: a pipeline with no StageTransition rows falls back to the
            // on-the-fly defaults (PipelineWorkflowResolver), and a test that needs any-to-any moves calls AllowAnyMove().
            seedContext.TransitionEffect.RemoveRange(seedContext.TransitionEffect.ToList());
            seedContext.StageTransition.RemoveRange(seedContext.StageTransition.ToList());
            seedContext.SaveChanges();
        }

        using (var tenantContext = TenantDataContextType.Create(TenantOptions, TenantId))
        {
            AdminRoleId = tenantContext.Role.Single(x => x.Name == "Admin").Id;
            RecruiterRoleId = tenantContext.Role.Single(x => x.Name == "Recruiter").Id;
        }
    }

    /// <summary>Creates a ServiceBase-derived service under test, passing
    /// <see cref="serviceConfiguration"/> as the first constructor argument followed by any
    /// explicit extra dependencies the target constructor also needs — e.g.
    /// UserAccountService's AdminDataContextType (pass <see cref="OpenAdminContext"/>()).</summary>
    protected T GetService<T>(params object[] ctorArgs)
        => (T)Activator.CreateInstance(typeof(T), new object[] { serviceConfiguration }.Concat(ctorArgs).ToArray())!;

    /// <summary>IJobAuthorizationService, wired the same way DI wires it (itself needs
    /// IUserAccountService — TIER0-CHUNK2-SPEC.md). Use this to build TicketService/JobService
    /// under test: <c>GetService&lt;TicketService&gt;(GetJobAuthorizationService())</c>.</summary>
    protected IJobAuthorizationService GetJobAuthorizationService()
        => GetService<JobAuthorizationService>(GetService<UserAccountService>(OpenAdminContext()));

    /// <summary>TicketService's constructor grew a third dependency, ITicketFilterEvaluator,
    /// in TIER0-CHUNK5-SPEC.md, a fourth, ITicketEmailService, in TIER0-CHUNK14-SPEC.md
    /// (BulkMoveStage's "-with-template" email send, §0 Decision 3), a fifth/sixth,
    /// ITransitionRuleEvaluationService/ITransitionEffectExecutionService, in
    /// TIER0-CHUNK16-SPEC.md (MoveStage's rule-evaluation/effect-execution steps), and a
    /// seventh, IAuditService, in TIER0-CHUNK21-SPEC.md §7 (Delete's tombstone audit write) —
    /// every existing call site that built one through
    /// GetService&lt;TicketService&gt;(GetJobAuthorizationService()) needed the same extra
    /// arguments, so this wraps that instead of editing every test individually.</summary>
    protected TicketService GetTicketService()
        => GetService<TicketService>(
            GetJobAuthorizationService(),
            GetService<AuditService>(),
            new TicketFilterEvaluator(),
            GetTicketEmailService(),
            GetTransitionRuleEvaluationService(),
            GetTransitionEffectExecutionService(),
            GetAutomationTriggerService());

    /// <summary>Chunk 50b: the same TicketService with a chat notifier, for the tests that prove Create / MoveStage publish chat events.</summary>
    protected TicketService GetTicketService(Nullref.HireHub.Services.Core.Features.Chat.Services.IChatNotifier chatNotifier)
        => GetService<TicketService>(
            GetJobAuthorizationService(),
            GetService<AuditService>(),
            new TicketFilterEvaluator(),
            GetTicketEmailService(),
            GetTransitionRuleEvaluationService(),
            GetTransitionEffectExecutionService(),
            GetAutomationTriggerService(),
            chatNotifier);

    /// <summary>TIER0-CHUNK17-SPEC.md Section 5 -- the real trigger service, wired with the
    /// real action-execution service below. Fire no-ops for every existing test by default
    /// (Company.AutomationsEnabled defaults false, per TestBase's own seed), so wiring this
    /// into GetTicketService()/every CandidateService BuildService() is zero behavior change
    /// for a test that never turns AutomationsEnabled on.</summary>
    protected AutomationTriggerService GetAutomationTriggerService()
        => GetService<AutomationTriggerService>(new TicketFilterEvaluator(), GetAutomationActionExecutionService());

    /// <summary>TIER0-CHUNK17-SPEC.md Section 6 -- the action runner. Resolves
    /// ITicketService/ICandidateService lazily via a small local IServiceProvider (see
    /// AutomationActionExecutionService's own doc comment for why it can't take them as direct
    /// constructor dependencies) rather than through GetTicketService()/a CandidateService
    /// BuildService() -- those build a TicketService/CandidateService wired with the REAL
    /// GetAutomationTriggerService(), which would recurse back into this same method. The
    /// MoveStage/AddTag actions this executes always pass isAutomationOriginated: true, which
    /// makes even the real Fire a no-op (Section 0 Decision 13), so wiring these inner
    /// instances with a no-op IAutomationTriggerService instead is behaviorally identical and
    /// avoids a constructor-time circular dependency in the test double graph, the same cycle
    /// AutomationActionExecutionService's own doc comment describes for production DI.</summary>
    protected AutomationActionExecutionService GetAutomationActionExecutionService()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ITicketService>(GetService<TicketService>(
            GetJobAuthorizationService(),
            GetService<AuditService>(),
            new TicketFilterEvaluator(),
            GetTicketEmailService(),
            GetTransitionRuleEvaluationService(),
            GetTransitionEffectExecutionService(),
            new NoopAutomationTriggerService()));
        services.AddSingleton<ICandidateService>(GetService<CandidateService>(
            GetService<AuditService>(),
            new FakeResumeStorageService(),
            new FakeResumeParsingService(null),
            GetJobAuthorizationService(),
            new NoopAutomationTriggerService()));
        var provider = services.BuildServiceProvider();

        return GetService<AutomationActionExecutionService>(GetTicketEmailService(), provider);
    }

    /// <summary>Used only to build the "inner" TicketService/CandidateService instances
    /// GetAutomationActionExecutionService() wires up for its own MoveStage/AddTag actions --
    /// see that method's own doc comment for why a no-op is behaviorally identical to the real
    /// thing there.</summary>
    private sealed class NoopAutomationTriggerService : IAutomationTriggerService
    {
        public Task Fire(
            AutomationTriggerKindConstants kind,
            Guid? ticketId = null,
            Guid? candidateId = null,
            Guid? stageId = null,
            bool isAutomationOriginated = false)
            => Task.CompletedTask;
    }

    /// <summary>A real TicketEmailService wired with a capturing FakeEmailSender (no real file/
    /// network I/O) — used by GetTicketService() so BulkMoveStage's optional email-send path has
    /// something real, if uninteresting, to call. Tests that care about what was actually "sent"
    /// build TicketEmailService directly instead (see TicketEmailServiceTests.BuildService).</summary>
    protected TicketEmailService GetTicketEmailService()
        => GetService<TicketEmailService>(GetJobAuthorizationService(), GetService<AuditService>(), new FakeEmailSender(), new EmailRenderingService());

    /// <summary>TIER0-CHUNK16-SPEC.md §7 — the rule evaluator, real (no fake), reading whatever
    /// StageTransition/TransitionRule rows a test seeds into the same in-memory tenant database
    /// GetTicketService()'s own TenantContext reads from.</summary>
    protected TransitionRuleEvaluationService GetTransitionRuleEvaluationService()
        => GetService<PermissiveTransitionRuleEvaluationService>();

    /// <summary>The REAL evaluator, workflow enforcement included. <see cref="GetTransitionRuleEvaluationService"/> (and so
    /// <see cref="GetTicketService()"/>) hands out one that allows every move, so the many tests about gates, effects, history and
    /// automation can move tickets wherever they like without arranging a workflow first. Tests of the workflow itself use this,
    /// or <see cref="GetEnforcingTicketService"/>.</summary>
    protected TransitionRuleEvaluationService GetEnforcingTransitionRuleEvaluationService()
        => GetService<TransitionRuleEvaluationService>();

    /// <summary>A TicketService whose MoveStage enforces the pipeline's workflow (see <see cref="GetEnforcingTransitionRuleEvaluationService"/>).</summary>
    protected TicketService GetEnforcingTicketService()
        => GetService<TicketService>(
            GetJobAuthorizationService(),
            GetService<AuditService>(),
            new TicketFilterEvaluator(),
            GetTicketEmailService(),
            GetEnforcingTransitionRuleEvaluationService(),
            GetTransitionEffectExecutionService(),
            GetAutomationTriggerService());

    /// <summary>The real evaluator with the workflow check switched off: every move is allowed.</summary>
    private sealed class PermissiveTransitionRuleEvaluationService(IServiceConfiguration serviceConfiguration)
        : TransitionRuleEvaluationService(serviceConfiguration)
    {
        public override Task<bool> IsMoveAllowed(Guid pipelineId, Guid fromStageId, Guid toStageId) => Task.FromResult(true);

        public override Task EnsureMoveAllowed(Guid pipelineId, Guid fromStageId, Guid toStageId) => Task.CompletedTask;
    }

    /// <summary>TIER0-CHUNK16-SPEC.md §7 — the effect runner, wired with the same
    /// GetTicketEmailService() TicketService itself uses, so a test asserting on the
    /// FakeEmailSender's captured sends also sees a SendEmail effect's own send.</summary>
    protected TransitionEffectExecutionService GetTransitionEffectExecutionService()
        => GetService<TransitionEffectExecutionService>(GetTicketEmailService(), GetService<Nullref.HireHub.Services.Core.Features.Assignment.Services.AssignmentService>(GetJobAuthorizationService(), GetService<AuditService>()), GetSubmittalService());

    /// <summary>Chunk 58a: the submittal service, wired like the assignment service above.</summary>
    protected Nullref.HireHub.Services.Core.Features.Submittal.Services.SubmittalService GetSubmittalService()
        => GetService<Nullref.HireHub.Services.Core.Features.Submittal.Services.SubmittalService>(GetJobAuthorizationService(), GetService<AuditService>(), GetEnforcingTransitionRuleEvaluationService());

    /// <summary>TIER0-CHUNK16-SPEC.md §7 — StageTransition/TransitionRule/TransitionEffect CRUD.</summary>
    protected WorkflowService GetWorkflowService()
        => GetService<WorkflowService>();

    /// <summary>TIER0-CHUNK17-SPEC.md §7 (Session 3) — AutomationRule/AutomationAction CRUD +
    /// ListRuns, the automation feature's own CRUD-for-config-objects sibling to
    /// GetWorkflowService() above.</summary>
    protected AutomationService GetAutomationService()
        => GetService<AutomationService>();

    /// <summary>TIER0-CHUNK21-SPEC.md § 14 (Session 3) -- LegalHold CRUD, RetentionPolicy
    /// CRUD/history, and GetComparablePositions. Only IAuditService as an extra constructor
    /// dependency, same explicit-sibling-service-dependency shape DemographicDataService
    /// already uses.</summary>
    protected RecordKeepingService GetRecordKeepingService()
        => GetService<RecordKeepingService>(GetService<AuditService>());

    /// <summary>TIER0-CHUNK21-SPEC.md §9 (Session 4) -- the purge worker. Only IAuditService as
    /// an extra constructor dependency, same shape GetRecordKeepingService() already uses.</summary>
    protected RetentionPurgeService GetRetentionPurgeService()
        => GetService<RetentionPurgeService>(GetService<AuditService>());

    /// <summary>Creates a UserAccount holding the seeded Admin role and signs in as them, then
    /// returns their id. TicketService.List/ListBoard now authorize server-side
    /// (TIER0-CHUNK2-SPEC.md §5/§7) rather than trusting the controller completely, so a test
    /// exercising them needs a real, permissioned caller — an anonymous/no-Role UserId (the
    /// TestBase default before this chunk) now correctly sees nothing.</summary>
    protected Guid SignInAsAdmin()
    {
        var service = GetService<UserAccountService>(OpenAdminContext());
        var user = service.Create(new CreateUserAccountModel
        {
            Email = $"{Guid.NewGuid():N}@test.local",
            FirstName = "Test",
            LastName = "Admin",
            Password = "correct-horse-9",
            RoleList = [AdminRoleId],
        }).GetAwaiter().GetResult();

        SignInAs(user.UserId);
        return user.UserId;
    }

    /// <summary>Creates a UserAccount holding a fresh, single-purpose Role granting exactly
    /// <paramref name="permissions"/> tenant-wide (empty means none at all), signs in as them,
    /// and returns their id. Lets a Chunk 2 test arrange "a caller with no tenant-wide
    /// permission, relying only on a JobRoleActor grant" precisely, rather than reusing the
    /// broad seeded Admin/Recruiter roles.</summary>
    protected Guid SignInAsUserWithPermissions(params PermissionConstants[] permissions)
    {
        Guid roleId;
        using (var context = OpenTenantContext())
        {
            var role = new TenantEntity.Role
            {
                Name = $"test-role-{Guid.NewGuid():N}",
                Permissions = permissions.ToList(),
                IsEditable = true,
            };
            context.Role.Add(role);
            context.SaveChanges();
            roleId = role.Id;
        }

        var service = GetService<UserAccountService>(OpenAdminContext());
        var user = service.Create(new CreateUserAccountModel
        {
            Email = $"{Guid.NewGuid():N}@test.local",
            FirstName = "Test",
            LastName = "User",
            Password = "correct-horse-9",
            RoleList = [roleId],
        }).GetAwaiter().GetResult();

        SignInAs(user.UserId);
        return user.UserId;
    }

    /// <summary>Creates an AdminServiceBase-derived service under test (AuthService,
    /// TenantProvisioningService). These have no IServiceConfiguration at all, so unlike
    /// <see cref="GetService{T}"/> this passes a logger factory + a fresh AdminDataContextType
    /// (see <see cref="OpenAdminContext"/>) as the first two constructor arguments, followed by
    /// any explicit extra dependencies the target constructor also needs.</summary>
    protected T GetAdminService<T>(params object[] ctorArgs)
        => (T)Activator.CreateInstance(typeof(T), new object[] { NullLoggerFactory.Instance, OpenAdminContext() }.Concat(ctorArgs).ToArray())!;

    /// <summary>Chunk 57b: inserts a staffing client with one facility and returns both ids; <paramref name="facilityName"/> defaults to "{name} General". Optionally points jobs at the facility.</summary>
    protected (Guid ClientId, Guid FacilityId) SeedClientWithFacility(string name = "Mercy Health", string? facilityName = null, params Guid[] jobIds)
    {
        using var context = OpenTenantContext();
        var client = new TenantEntity.Client { Name = name };
        var facility = new TenantEntity.Facility { ClientId = client.Id, Name = facilityName ?? name + " General" };
        context.Client.Add(client);
        context.Facility.Add(facility);
        foreach (var job in context.Job.Where(x => jobIds.Contains(x.Id)))
        {
            job.FacilityId = facility.Id;
            job.Facility = facility.Name;
        }

        context.SaveChanges();
        return (client.Id, facility.Id);
    }

    /// <summary>Chunk 67b: a placement of <paramref name="candidateId"/> at <paramref name="facilityId"/> (its own pipeline, job, Hired ticket and assignment, so it never disturbs a test's own world) with a staff evaluation, and returns the evaluation id.
    /// By default the evaluation holds an active Do Not Return of the given scope set on <paramref name="setAt"/>; <paramref name="cleared"/> makes it a cleared one, <paramref name="doNotReturn"/> false a plain rating-only evaluation.
    /// <paramref name="start"/> is the assignment's start date (it ends 90 days later); <paramref name="recordedAt"/> defaults to <paramref name="setAt"/>.</summary>
    protected Guid SeedEvaluatedPlacement(Guid candidateId, Guid facilityId, DoNotReturnScopeConstants scope = DoNotReturnScopeConstants.Facility, bool doNotReturn = true, bool cleared = false,
        DateTime? setAt = null, int? rating = null, bool? wouldRehire = null, DateOnly? start = null, DateTime? recordedAt = null, AssignmentEvaluationSourceConstants source = AssignmentEvaluationSourceConstants.Staff,
        AssignmentStatusConstants? status = null, Guid? recruiterUserId = null)
    {
        var at = setAt ?? new DateTime(2026, 9, 12, 10, 0, 0, DateTimeKind.Utc);
        using var context = OpenTenantContext();
        var pipeline = new TenantEntity.Pipeline { Name = $"placement-{Guid.NewGuid():N}" };
        context.Pipeline.Add(pipeline);
        var hired = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Hired", Ordinal = 0, Kind = StageKindConstants.Hired, Milestone = StageMilestoneConstants.Hired };
        context.PipelineStage.Add(hired);
        var job = new TenantEntity.Job { Title = "Past job", PipelineId = pipeline.Id, FacilityId = facilityId, RecruiterUserId = recruiterUserId };
        context.Job.Add(job);
        var ticket = new TenantEntity.Ticket { PortalToken = Guid.NewGuid().ToString("N"), Title = "card", CandidateId = candidateId, JobId = job.Id, CurrentStageId = hired.Id, CurrentStageEnteredAt = at };
        context.Ticket.Add(ticket);
        var first = start ?? new DateOnly(2026, 1, 5);
        var assignment = new TenantEntity.Assignment { TicketId = ticket.Id, CandidateId = candidateId, JobId = job.Id, FacilityId = facilityId, StartDate = first, EndDate = first.AddDays(90), Status = status };
        context.Assignment.Add(assignment);
        var evaluation = new TenantEntity.AssignmentEvaluation
        {
            AssignmentId = assignment.Id, Source = source, Rating = rating, WouldRehire = wouldRehire, DoNotReturn = doNotReturn && !cleared, DoNotReturnScope = doNotReturn ? scope : null,
            DoNotReturnSetAt = doNotReturn ? at : null, DoNotReturnSetByUserId = doNotReturn ? Guid.NewGuid() : null, DoNotReturnClearedAt = doNotReturn && cleared ? at.AddDays(3) : null,
            RecordedByUserId = Guid.NewGuid(), RecordedAt = recordedAt ?? at,
        };
        context.AssignmentEvaluation.Add(evaluation);
        context.SaveChanges();
        return evaluation.Id;
    }

    /// <summary>Inserts an IntegrationClient (Chunk 46b) into the caller's tenant schema and returns its id -
    /// the client every API token is bound to (a new token cannot be created without one).</summary>
    protected Guid SeedIntegrationClient(
        string slug = "board-a",
        string name = "Board A",
        bool isActive = true,
        Guid? defaultPipelineId = null,
        Guid? defaultRecruiterUserId = null)
    {
        using var context = OpenTenantContext();
        var client = new TenantEntity.IntegrationClient
        {
            Name = name,
            Slug = slug,
            SourceLabel = name,
            IsActive = isActive,
            DefaultPipelineId = defaultPipelineId,
            DefaultRecruiterUserId = defaultRecruiterUserId,
        };
        context.IntegrationClient.Add(client);
        context.SaveChanges();
        return client.Id;
    }

    /// <summary>Makes every move between the pipeline's current stages allowed: replaces the pipeline's StageTransition rows with one
    /// "Any move (test)" row per ordered stage pair (null pipelineId = the seeded default pipeline). For tests about something other
    /// than the workflow (gates, effects, history) that move a ticket wherever they like. Call it AFTER the test has added every
    /// stage it will use, since a pipeline that has rows allows only those rows.</summary>
    protected void AllowAnyMove(Guid? pipelineId = null)
    {
        using var context = OpenTenantContext();
        var id = pipelineId ?? context.Pipeline.Single(x => x.IsDefault).Id;
        context.StageTransition.RemoveRange(context.StageTransition.Where(x => x.PipelineId == id).ToList());
        var stages = context.PipelineStage.Where(x => x.PipelineId == id).ToList();
        foreach (var source in stages)
        {
            foreach (var target in stages.Where(x => x.Id != source.Id))
                context.StageTransition.Add(new TenantEntity.StageTransition { PipelineId = id, FromStageId = source.Id, ToStageId = target.Id, Name = "Any move (test)", IsActive = true });
        }

        context.SaveChanges();
    }

    /// <summary>Says who the services under test should think is calling — the unit-test
    /// equivalent of a request arriving with that account's bearer token/tenant.</summary>
    protected void SignInAs(Guid userId) => userContext.UserId = userId;

    /// <summary>A fresh context opened against the same in-memory database, for arranging
    /// fixture rows a test needs beyond the base seed, or for asserting on raw entity state.</summary>
    protected TenantDataContextType OpenTenantContext() => TenantDataContextType.Create(TenantOptions, TenantId);

    protected AdminDataContextType OpenAdminContext() => AdminDataContextType.Create(AdminOptions);

    /// <summary>A fresh context opened against the demographic in-memory database — the SAME
    /// physical InMemory database every call to <see cref="GetDemographicService"/> uses, so a
    /// test can arrange/assert on CandidateDemographic rows directly without going through
    /// IDemographicDataService (e.g. to prove a row landed here and NOT in the tenant schema —
    /// TIER0-CHUNK3-SPEC.md §10).</summary>
    protected DemographicDataContextType OpenDemographicContext() => DemographicDataContextType.Create(DemographicOptions, TenantId);

    /// <summary>DemographicDataService takes DbContextOptions/IUserContextService/IAuditService
    /// directly rather than IServiceConfiguration (see its own doc comment), so it can't be built
    /// through <see cref="GetService{T}"/> — this mirrors that constructor shape instead, reusing
    /// the same userContext (so TenantId/UserId match whatever <see cref="SignInAs"/> set) and a
    /// real AuditService so Submit/Decline/GetAggregates' audit writes land in TenantOptions.</summary>
    protected DemographicDataService GetDemographicService()
        => new(OpenDemographicContext(), GetService<AuditService>());

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed) return;
        if (disposing)
        {
            using var tenantContext = TenantDataContextType.Create(TenantOptions, TenantId);
            tenantContext.Database.EnsureDeleted();
            using var adminContext = AdminDataContextType.Create(AdminOptions);
            adminContext.Database.EnsureDeleted();
            using var demographicContext = DemographicDataContextType.Create(DemographicOptions, TenantId);
            demographicContext.Database.EnsureDeleted();
        }
        _disposed = true;
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }
}
