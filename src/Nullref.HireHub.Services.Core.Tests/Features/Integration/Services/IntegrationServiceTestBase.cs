using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Services;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;
using Nullref.HireHub.Services.Core.Features.Job.Services;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Automation.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Integration.Services;

/// <summary>
/// Shared arrangement for the Chunk 46c Integration feature tests: two clients (A and B) in the one tenant, a services
/// factory per client (each with its OWN <see cref="IntegrationClientContextService"/>, the way the middleware fills it per
/// request), the company switches, and job / ticket / question seeds. The tenant-isolation tests build a second tenant
/// database inline (see <see cref="BuildOtherTenant"/>).
/// </summary>
public abstract class IntegrationServiceTestBase : TestBase
{
    protected const string SiteBaseUrl = "https://hirehub.example";
    protected const string TenantSlug = "acme";

    protected readonly Guid ClientA;
    protected readonly Guid ClientB;

    /// <summary>The API token each client's requests arrive on (Chunk 46d: the audit trail records it as the actor).</summary>
    protected readonly Guid TokenA = Guid.NewGuid();
    protected readonly Guid TokenB = Guid.NewGuid();

    protected IntegrationServiceTestBase()
    {
        ClientA = SeedIntegrationClient("board-a", "Board A");
        ClientB = SeedIntegrationClient("board-b", "Board B");

        using var admin = OpenAdminContext();
        admin.Tenant.Add(new AdminEntity.Tenant(TenantId) { Name = "Acme", Slug = TenantSlug, IsCreated = true });
        admin.SaveChanges();
    }

    /// <summary>What IntegrationClientMiddleware would put in the scoped context for this client's request.</summary>
    protected IntegrationClientContextService ContextFor(Guid clientId)
    {
        using var context = OpenTenantContext();
        var client = context.IntegrationClient.AsNoTracking().Single(x => x.Id == clientId);
        return new IntegrationClientContextService
        {
            ClientId = client.Id,
            Name = client.Name,
            Slug = client.Slug,
            SourceLabel = client.SourceLabel,
            DefaultPipelineId = client.DefaultPipelineId,
            DefaultRecruiterUserId = client.DefaultRecruiterUserId,
            CanReadPostings = client.CanReadPostings,
            TokenId = clientId == ClientA ? TokenA : TokenB,
        };
    }

    protected IntegrationCareerSiteLinks CareerSiteLinks(bool withBaseUrl = true)
        => GetService<IntegrationCareerSiteLinks>(
            OpenAdminContext(),
            new ConfigurationBuilder().AddInMemoryCollection(withBaseUrl ? new Dictionary<string, string?> { ["PublicSiteBaseUrl"] = SiteBaseUrl + "/" } : []).Build());

    protected JobService JobService() => GetService<JobService>(GetJobAuthorizationService());

    protected IntegrationJobService Jobs(Guid clientId, bool withBaseUrl = true)
        => GetService<IntegrationJobService>(ContextFor(clientId), CareerSiteLinks(withBaseUrl), UserResolver(clientId), JobService());

    protected IntegrationUserResolver UserResolver(Guid clientId) => GetService<IntegrationUserResolver>(ContextFor(clientId));

    protected IntegrationPostingService Postings(Guid clientId)
        => GetService<IntegrationPostingService>(ContextFor(clientId), CareerSiteLinks());

    /// <summary>The candidate service under test, with a recording automation trigger (it must never be called) and the fake
    /// resume store; the audit service reads the same client context, like the DI graph does.</summary>
    protected IntegrationCandidateService Candidates(Guid clientId, RecordingTrigger? trigger = null, FakeResumeStorageService? storage = null)
    {
        var context = ContextFor(clientId);
        storage ??= new FakeResumeStorageService();
        var candidateService = GetService<CandidateService>(
            GetService<AuditService>(context), storage, new FakeResumeParsingService(null), GetJobAuthorizationService(), trigger ?? new RecordingTrigger());
        return GetService<IntegrationCandidateService>(context, candidateService, storage, ApplicationViewBuilder(), GetService<AuditService>(context));
    }

    protected IntegrationApplicationViewBuilder ApplicationViewBuilder(bool withBaseUrl = true)
        => GetService<IntegrationApplicationViewBuilder>(CareerSiteLinks(withBaseUrl));

    /// <summary>The application service under test with the REAL ticket service (real automation trigger service inside it), so
    /// "no automation fires" is proven against the real guard and not a stub.</summary>
    protected IntegrationApplicationService Applications(Guid clientId, IConfiguration? integrityConfiguration = null, bool withBaseUrl = true)
    {
        var context = ContextFor(clientId);
        var candidates = Candidates(clientId);
        return GetService<IntegrationApplicationService>(
            context,
            candidates,
            ApplicationViewBuilder(withBaseUrl),
            GetService<ApplicationIntegrityService>(integrityConfiguration ?? new ConfigurationBuilder().Build()),
            GetTicketService(),
            GetService<AuditService>(context),
            UserResolver(clientId),
            null!);
    }

    protected sealed class RecordingTrigger : IAutomationTriggerService
    {
        public List<AutomationTriggerKindConstants> Calls { get; } = [];

        public Task Fire(AutomationTriggerKindConstants kind, Guid? ticketId = null, Guid? candidateId = null, Guid? stageId = null, bool isAutomationOriginated = false)
        {
            Calls.Add(kind);
            return Task.CompletedTask;
        }
    }

    protected IntegrationCompanyService Company(bool withBaseUrl = true)
        => GetService<IntegrationCompanyService>(CareerSiteLinks(withBaseUrl));

    protected void EnablePostings(Guid clientId, bool enabled = true)
    {
        using var context = OpenTenantContext();
        context.IntegrationClient.Single(x => x.Id == clientId).CanReadPostings = enabled;
        context.SaveChanges();
    }

    protected void ConfigureCompany(Action<TenantEntity.Company> change)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault();
        if (company == null)
        {
            company = new TenantEntity.Company { Name = "Acme Health" };
            context.Company.Add(company);
        }

        change(company);
        context.SaveChanges();
    }

    protected static UpsertIntegrationJobModel Push(
        string title = "Travel Physical Therapist",
        IntegrationJobStatusConstants? status = IntegrationJobStatusConstants.Open,
        bool post = false,
        string? externalUrl = null,
        DateTime? sourceUpdatedAt = null,
        bool compensation = false,
        string? description = "Plain text")
        => new()
        {
            Title = title,
            Summary = "13-week outpatient ortho contract",
            Description = description,
            Location = "Austin, TX",
            Specialty = "Outpatient Orthopedics",
            Facility = "St. David's Medical Center",
            EmploymentType = "Travel",
            StartDate = new DateOnly(2026, 11, 2),
            DurationWeeks = 13,
            Shift = "Days, 4x10",
            Compensation = compensation
                ? new IntegrationCompensationModel { Min = 2100, Max = 2400, Currency = "usd", Period = CompensationPeriodConstants.Weekly }
                : null,
            Status = status,
            PostToCareerSite = post,
            ExternalUrl = externalUrl ?? (post ? "https://board-a.example/jobs/4821" : null),
            SourceUpdatedAt = sourceUpdatedAt,
        };

    /// <summary>The same payload as <paramref name="push"/>, as one item of a <c>jobs:batch</c> call under <paramref name="externalId"/>.</summary>
    protected static BatchIntegrationJobItemModel Item(string externalId, UpsertIntegrationJobModel push)
        => new()
        {
            ExternalId = externalId,
            Title = push.Title,
            Summary = push.Summary,
            Description = push.Description,
            Location = push.Location,
            Specialty = push.Specialty,
            Facility = push.Facility,
            EmploymentType = push.EmploymentType,
            StartDate = push.StartDate,
            DurationWeeks = push.DurationWeeks,
            Shift = push.Shift,
            Compensation = push.Compensation,
            Status = push.Status,
            PostToCareerSite = push.PostToCareerSite,
            ExternalUrl = push.ExternalUrl,
            ExternalRecruiterUserId = push.ExternalRecruiterUserId,
            ExternalActors = push.ExternalActors,
            SourceUpdatedAt = push.SourceUpdatedAt,
        };

    protected static BatchUpsertIntegrationJobsModel Batch(params BatchIntegrationJobItemModel[] items) => new() { Items = items.ToList() };

    /// <summary>A user account (default password hash, Recruiter role) and, when <paramref name="link"/>, this client's reference to it under
    /// <paramref name="externalId"/> (what an item of POST /users:batch leaves behind). Returns the HireHub user id.</summary>
    protected Guid SeedUser(Guid clientId, string externalId, bool active = true, bool link = true)
    {
        using var context = OpenTenantContext();
        var account = new TenantEntity.UserAccount
        {
            Email = $"{Guid.NewGuid():N}@example.com", FirstName = "Linked", LastName = "Person", RoleList = [RecruiterRoleId], PasswordHash = "x", IsActive = active,
        };
        context.UserAccount.Add(account);
        context.SaveChanges();

        if (link)
        {
            context.ExternalReference.Add(new TenantEntity.ExternalReference
            {
                IntegrationClientId = clientId, EntityType = ExternalEntityTypeConstants.User, ExternalId = externalId, LocalId = account.UserId,
            });
            context.SaveChanges();
        }

        return account.UserId;
    }

    protected TenantEntity.Job SeedNativeJob(
        string title = "Native job", bool isPosted = false, bool isOpen = true, bool isConfidential = false, string? externalId = null,
        DateTime? modifiedAt = null)
    {
        using var context = OpenTenantContext();
        var job = new TenantEntity.Job
        {
            Title = title,
            PipelineId = context.Pipeline.Single(x => x.IsDefault).Id,
            IsPosted = isPosted,
            IsOpen = isOpen,
            IsConfidential = isConfidential,
            PostedAt = isPosted ? DateTime.UtcNow : null,
            ExternalId = externalId,
            Description = "Native description",
        };
        context.Job.Add(job);
        context.SaveChanges();
        return job;
    }

    protected TenantEntity.Job Row(Guid jobId)
    {
        using var context = OpenTenantContext();
        return context.Job.AsNoTracking().Single(x => x.Id == jobId);
    }

    protected List<JobEventTypeConstants> EventTypes(Guid jobId)
    {
        using var context = OpenTenantContext();
        return context.JobEvent.AsNoTracking().Where(x => x.JobId == jobId).OrderBy(x => x.OccurredAt).ThenBy(x => x.CreatedTimestamp)
            .Select(x => x.EventType).ToList();
    }

    protected int JobCount()
    {
        using var context = OpenTenantContext();
        return context.Job.Count();
    }

    /// <summary>A live (Active-stage) or terminal ticket on the job; returns the ticket id.</summary>
    protected Guid SeedTicket(Guid jobId, StageKindConstants stageKind = StageKindConstants.Active)
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Job.Single(x => x.Id == jobId).PipelineId;
        var stage = context.PipelineStage.First(x => x.PipelineId == pipelineId && x.Kind == stageKind);
        var candidate = new TenantEntity.Candidate { FirstName = "Casey", LastName = "Applicant", Email = $"{Guid.NewGuid():N}@example.com" };
        context.Candidate.Add(candidate);
        var ticket = new TenantEntity.Ticket
        {
            Title = "Casey Applicant",
            CandidateId = candidate.Id,
            JobId = jobId,
            CurrentStageId = stage.Id,
            CurrentStageEnteredAt = DateTime.UtcNow,
            PortalToken = Guid.NewGuid().ToString("N"),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();
        return ticket.Id;
    }

    /// <summary>A screener question on the job (a tenant-wide custom field plus its job link).</summary>
    protected Guid SeedQuestion(Guid jobId, string name, bool required = false, bool confidential = false, int order = 0,
        CustomFieldTypeConstants type = CustomFieldTypeConstants.Text, bool? requiredOverride = null, string? ghost = null)
    {
        using var context = OpenTenantContext();
        var field = new TenantEntity.CustomField { Name = name, Type = type, IsRequired = required, IsConfidential = confidential, GhostText = ghost };
        context.CustomField.Add(field);
        context.JobCustomField.Add(new TenantEntity.JobCustomField { JobId = jobId, CustomFieldId = field.Id, DisplayOrder = order, IsRequiredOverride = requiredOverride });
        context.SaveChanges();
        return field.Id;
    }

    protected sealed record OtherTenant(Guid TenantId, IntegrationJobService Jobs, IntegrationPostingService Postings, Guid ClientId, DbContextOptions<TenantDataContextType> Options);

    /// <summary>A second tenant (own in-memory tenant database) with its own client "board-a" and services.</summary>
    protected OtherTenant BuildOtherTenant(bool canReadPostings = true)
    {
        var tenantId = Guid.NewGuid();
        var options = new DbContextOptionsBuilder<TenantDataContextType>()
            .UseInMemoryDatabase($"second-tenant-{tenantId:N}")
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        Guid clientId;
        using (var seed = TenantDataContextType.Create(options, tenantId))
        {
            seed.Database.EnsureCreated();
            new TenantSeedDataService().Seed(seed).GetAwaiter().GetResult();
            var client = new TenantEntity.IntegrationClient { Name = "Board A", Slug = "board-a", SourceLabel = "Board A", CanReadPostings = canReadPostings };
            seed.IntegrationClient.Add(client);
            seed.SaveChanges();
            clientId = client.Id;
        }

        var userContext = new Nullref.HireHub.Infrastructure.UserContextModel { TenantId = tenantId };
        var configuration = new Nullref.HireHub.Services.Models.ServiceConfiguration(TenantDataContextType.Create(options, tenantId), NullLoggerFactory.Instance, userContext);
        var context = new IntegrationClientContextService { ClientId = clientId, Name = "Board A", Slug = "board-a", SourceLabel = "Board A", CanReadPostings = canReadPostings };
        var links = new IntegrationCareerSiteLinks(configuration, OpenAdminContext(), new ConfigurationBuilder().Build());
        var jobService = new JobService(configuration, GetJobAuthorizationService());
        return new OtherTenant(tenantId,
            new IntegrationJobService(configuration, context, links, new IntegrationUserResolver(configuration, context), jobService),
            new IntegrationPostingService(configuration, context, links),
            clientId, options);
    }
}
