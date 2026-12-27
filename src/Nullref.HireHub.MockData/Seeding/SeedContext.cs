using Microsoft.Extensions.Configuration;
using Nullref.Common.AwsFakes;
using Nullref.HireHub.DocumentStorage.Models;
using Nullref.HireHub.DocumentStorage.Services;
using Nullref.Docuparse.Parsing;
using Nullref.HireHub.Services.Core.Features.ApiToken.Services;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.Chat.Services;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;
using Nullref.HireHub.Services.Core.Features.Message.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Everything one tenant's seeding needs: the simulated clock and timeline, the RNG, the acting-user
/// context, and every Services.Core feature service composed by hand over ONE long-lived
/// TenantDataContext (same manual composition as Services.Core.Tests' TestBase, written out).
/// </summary>
public sealed class SeedContext
{
    public required DemoTenantProfile Profile { get; init; }
    public required MockDataSeederOptions Options { get; init; }
    public required Rng Rng { get; init; }
    public required SimulationClock Clock { get; init; }
    public required Timeline Timeline { get; init; }
    public required ILogger Logger { get; init; }
    public required ILoggerFactory LoggerFactory { get; init; }
    public required Guid TenantId { get; init; }
    public required TenantDataContextType TenantContext { get; init; }
    public required DemographicDataContextType DemographicContext { get; init; }
    public required UserContextModel UserContext { get; init; }
    public required AdminDataContextType AdminContext { get; init; }

    // ---- The building blocks the services above are composed from, exposed so a seeding step that needs a service
    // SeedContext does not carry (credentials, availability, referrals, notifications, integration users, ...) can compose
    // it the same way, over the same long-lived context, without growing this class for every feature. ----
    public required ServiceConfiguration ServiceConfig { get; init; }
    public required JobAuthorizationService JobAuth { get; init; }
    public required AuditService Audit { get; init; }
    public required IConfiguration Configuration { get; init; }
    public required LoggingEmailSender EmailSender { get; init; }
    public required UserAccountService UserAccountService { get; init; }

    /// <summary>Latest simulated instant any step may use: a few minutes before the real start of the
    /// run, so "today" activity is in the past while upcoming interviews are genuinely upcoming.</summary>
    public required DateTime Latest { get; init; }

    // ---- Filled in during setup ----
    public Dictionary<string, Guid> Users { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, PipelineMap> Pipelines { get; } = [];
    public Dictionary<string, Guid> EmailTemplates { get; } = [];
    public Dictionary<string, Guid> RejectReasons { get; } = [];
    public Dictionary<string, Guid> WithdrawReasons { get; } = [];
    public Dictionary<string, Guid> OfferDeclineReasons { get; } = [];
    public Guid OfferLetterTemplateId { get; set; }
    public Dictionary<string, Guid> CustomFields { get; } = [];

    /// <summary>Chunk 57a: facility id by facility name (case-insensitive), filled by ClientStory before any job exists.</summary>
    public Dictionary<string, Guid> FacilityIds { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The seeded facility a demo job or assignment names, or null when it names none.</summary>
    /// <summary>Chunk 58a: the client contacts a submittal at a facility is plausibly sent to (the facility's own contacts first, then the client-wide hiring, nursing, medical-director and MSP ones), filled by ClientStory.</summary>
    public Dictionary<Guid, List<Guid>> SubmittalContactIds { get; } = [];

    public Guid? FacilityIdFor(string? facilityName) => !string.IsNullOrWhiteSpace(facilityName) && FacilityIds.TryGetValue(facilityName.Trim(), out var id) ? id : null;
    public HashSet<string> UsedEmails { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> UsedPhones { get; } = [];
    public List<JobState> Jobs { get; } = [];
    /// <summary>Emails of the candidates whose wallet has a credential about to expire (filled by <see cref="CredentialStory"/>; <see cref="AssignmentStory"/> prefers one of them for the placement shown on the expiry radar).</summary>
    public HashSet<string> ExpiringWalletEmails { get; } = new(StringComparer.OrdinalIgnoreCase);
    public SeedStatistics Stats { get; } = new();
    /// <summary>Plaintext API tokens created for the integration clients (only known at creation). See Seeding/Integrations.cs.</summary>
    public List<SeededIntegrationToken> IntegrationTokens { get; } = [];

    // ---- Services ----
    public required RoleService Roles { get; init; }
    public required UserAccountService UserAccounts { get; init; }
    public required CompanyService Company { get; init; }
    public required PipelineService Pipeline { get; init; }
    public required CustomFieldService CustomField { get; init; }
    public required EmailTemplateService EmailTemplate { get; init; }
    public required OutcomeReasonService OutcomeReason { get; init; }
    public required OfferDeclineReasonService OfferDeclineReason { get; init; }
    public required OfferLetterTemplateService OfferLetterTemplate { get; init; }
    public required JobService Job { get; init; }
    public required ClientService Clients { get; init; }
    public required SubmittalService Submittals { get; init; }
    public required HotlistService Hotlists { get; init; }
    public required JobKickoffService Kickoff { get; init; }
    public required JobQuestionService JobQuestion { get; init; }
    public required ScorecardService Scorecard { get; init; }
    public required CandidateService Candidate { get; init; }
    public required TicketService Ticket { get; init; }
    public required TicketEmailService TicketEmail { get; init; }
    public required InterviewSchedulingService Interview { get; init; }
    public required InterviewSlotOfferService SlotOffer { get; init; }
    public required InterviewKitService InterviewKit { get; init; }
    public required ScorecardSubmissionService ScorecardSubmission { get; init; }
    public required OfferService Offer { get; init; }
    public required AnonymousApplicationService Application { get; init; }
    public required ApplicationIntegrityService Integrity { get; init; }
    public required DemographicDataService Demographic { get; init; }
    public required SavedViewService SavedView { get; init; }
    public required AutomationService Automation { get; init; }
    public required WorkflowService Workflow { get; init; }
    public required RecordKeepingService RecordKeeping { get; init; }
    public required ChatChannelService Chat { get; init; }
    public required IntegrationClientService IntegrationClients { get; init; }
    public required ApiTokenService ApiTokens { get; init; }
    /// <summary>Recruiter-side messaging (caller = <see cref="As"/>).</summary>
    public required MessageService Messages { get; init; }
    /// <summary>Candidate-side messaging (caller = <see cref="AsCandidate"/>).</summary>
    public required CandidateMessageService CandidateMessages { get; init; }
    public required CandidateContextService CandidateContext { get; init; }

    /// <summary>Makes <paramref name="userKey"/> the caller for the next service calls - every
    /// ActorUserId/AuthorUserId/SentByUserId etc. is read from here.</summary>
    public void As(string userKey)
    {
        UserContext.UserId = Users[userKey];
        UserContext.IpAddress = "10.20.0." + (userKey.Sum(c => (int)c) % 200 + 20); // deterministic, unlike string.GetHashCode
    }

    /// <summary>A member of the public (career-site applicant, candidate answering a token link).</summary>
    public void AsAnonymous(string? ipAddress = null)
    {
        UserContext.UserId = Guid.Empty;
        UserContext.IpAddress = ipAddress;
    }

    /// <summary>A candidate signed in to the candidate hub with their email (what the session token
    /// carries): the caller for <see cref="CandidateMessages"/> calls.</summary>
    public void AsCandidate(string email)
    {
        AsAnonymous("203.0.113." + (email.Sum(c => (int)c) % 200 + 20));
        CandidateContext.Email = email;
        CandidateContext.TenantId = TenantId;
    }

    public string Email(string userKey) => $"{UserKey(userKey).FirstName}.{UserKey(userKey).LastName}@{Profile.EmailDomain}".ToLowerInvariant();

    public DemoUser UserKey(string key) => Profile.Users.Single(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));

    public string AdminKey => Profile.Users.First(x => x.Role == DemoUserRole.Admin).Key;

    // ---- Time helpers. All staff activity lands in US business hours (16:00-23:59 UTC) on
    // weekdays; candidates apply whenever they like. ----

    /// <summary>A weekday business-hours instant on the same day as <paramref name="at"/> (or the next
    /// weekday), never before <paramref name="at"/>.</summary>
    public DateTime Business(DateTime at)
    {
        var t = at;
        if (t.Hour < 16) t = t.Date.AddHours(16).AddMinutes(Rng.Next(0, 90));
        if (t.Hour >= 23 && t.Minute > 30) t = t.Date.AddDays(1).AddHours(16).AddMinutes(Rng.Next(0, 90));
        while (t.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            t = t.Date.AddDays(1).AddHours(16).AddMinutes(Rng.Next(0, 120));
        return Clamp(t);
    }

    /// <summary>Days after <paramref name="from"/>, fractional allowed, snapped to business hours.</summary>
    public DateTime BusinessAfter(DateTime from, double days) => Business(from.AddDays(days).AddMinutes(Rng.Next(0, 240)));

    public DateTime Clamp(DateTime t) => t > Latest ? Latest : t;

    /// <summary>The latest weekday business-hours instant at or before <paramref name="at"/> - used
    /// when planning BACKWARDS from today, so snapping never pushes activity into the future
    /// (e.g. a run on a Saturday puts the most recent staff activity on Friday).</summary>
    public DateTime BusinessBefore(DateTime at)
    {
        var t = Clamp(at);
        if (t.Hour < 16) t = t.Date.AddDays(-1).AddHours(21).AddMinutes(Rng.Next(0, 150));
        else if (t.Hour == 23 && t.Minute > 30) t = t.Date.AddHours(22).AddMinutes(Rng.Next(0, 60));
        while (t.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            t = t.Date.AddDays(-1).AddHours(19).AddMinutes(Rng.Next(0, 240));
        return t > at ? at : t;
    }

    /// <summary>A future instant for things that are genuinely upcoming (interviews, slot options,
    /// offer start dates), measured from the REAL clock, snapped to a business-hours quarter hour.</summary>
    public DateTime FutureBusinessSlot(double minDays, double maxDays)
    {
        var day = DateTime.UtcNow.Date.AddDays(minDays + Rng.NextDouble() * (maxDays - minDays));
        day = day.Date;
        if (day <= DateTime.UtcNow.Date) day = DateTime.UtcNow.Date.AddDays(1);
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) day = day.AddDays(1);
        return DateTime.SpecifyKind(day.AddHours(16 + Rng.Next(0, 7)).AddMinutes(15 * Rng.Next(0, 4)), DateTimeKind.Utc);
    }

    /// <summary>Quarter-hour business slot on or after <paramref name="day"/> (simulated past).</summary>
    public DateTime PastBusinessSlot(DateTime day)
    {
        var d = day.Date;
        while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) d = d.AddDays(1);
        return DateTime.SpecifyKind(d.AddHours(16 + Rng.Next(0, 7)).AddMinutes(15 * Rng.Next(0, 4)), DateTimeKind.Utc);
    }

    /// <summary>Builds every service for one tenant over one TenantDataContext. Automation triggers
    /// are deliberately a no-op while seeding (rules are created at the very end, and the stories
    /// themselves are the "history" - a live trigger would add a second, unplanned one).</summary>
    public static SeedContext Create(
        DemoTenantProfile profile, MockDataSeederOptions options, Rng rng, SimulationClock clock, Timeline timeline,
        ILoggerFactory loggerFactory, Guid tenantId, TenantDataContextType tenantContext, DemographicDataContextType demographicContext,
        AdminDataContextType adminContext, UserContextModel userContext, DateTime latest)
    {
        var sc = new ServiceConfiguration(tenantContext, loggerFactory, userContext);
        var userAccounts = new UserAccountService(sc, adminContext);
        var jobAuth = new JobAuthorizationService(sc, userAccounts);
        var audit = new AuditService(sc);
        var noopAutomation = new NoopAutomationTriggerService();

        var serviceConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            // Recruiter messages e-mail the candidate a link to the candidate-hub thread; without a base URL
            // MessageService logs a warning per message and skips the e-mail.
            ["PublicSiteBaseUrl"] = "https://hirehub.example",
            ["EmailOutboxPath"] = string.IsNullOrWhiteSpace(options.EmailOutboxPath)
                ? Path.Combine(Path.GetTempPath(), "hirehub-mockdata-emails")
                : options.EmailOutboxPath,
        }).Build();

        var emailSender = new LoggingEmailSender(serviceConfig, loggerFactory.CreateLogger<LoggingEmailSender>());
        var candidateContext = new CandidateContextService();
        var ticketEmail = new TicketEmailService(sc, jobAuth, audit, emailSender, new EmailRenderingService());
        var transitionRules = new TransitionRuleEvaluationService(sc);
        var submittals = new SubmittalService(sc, jobAuth, audit, transitionRules);
        var hotlists = new HotlistService(sc, jobAuth, audit, ticketEmail);
        var ticket = new TicketService(sc, jobAuth, audit, new TicketFilterEvaluator(), ticketEmail,
            transitionRules, new TransitionEffectExecutionService(sc, ticketEmail, new Nullref.HireHub.Services.Core.Features.Assignment.Services.AssignmentService(sc, jobAuth, audit), submittals), noopAutomation);
        var interview = new InterviewSchedulingService(sc, jobAuth, audit, new NoopCalendarSyncService(loggerFactory.CreateLogger<NoopCalendarSyncService>()));
        var integrity = new ApplicationIntegrityService(sc, new ConfigurationBuilder().Build());
        var candidateService = new CandidateService(sc, audit, new DocumentResumeStorageService(
                new DocumentStorageService(sc, new S3ServiceFake(DocumentStorageSettings.DefaultFakeFolder),
                    new DocumentStorageSettings { BucketName = DocumentStorageSettings.DefaultFakeBucket })),
            new ResumeParsingService(ResumeDocumentParser.Default, loggerFactory.CreateLogger<ResumeParsingService>()), jobAuth, noopAutomation);

        return new SeedContext
        {
            Profile = profile,
            Options = options,
            Rng = rng,
            Clock = clock,
            Timeline = timeline,
            Logger = loggerFactory.CreateLogger("MockData." + profile.TenantName),
            LoggerFactory = loggerFactory,
            TenantId = tenantId,
            TenantContext = tenantContext,
            DemographicContext = demographicContext,
            UserContext = userContext,
            AdminContext = adminContext,
            ServiceConfig = sc,
            JobAuth = jobAuth,
            Audit = audit,
            Configuration = serviceConfig,
            EmailSender = emailSender,
            UserAccountService = userAccounts,
            Latest = latest,
            Roles = new RoleService(sc),
            UserAccounts = userAccounts,
            Company = new CompanyService(sc),
            Pipeline = new PipelineService(sc),
            CustomField = new CustomFieldService(sc),
            EmailTemplate = new EmailTemplateService(sc),
            OutcomeReason = new OutcomeReasonService(sc),
            OfferDeclineReason = new OfferDeclineReasonService(sc),
            OfferLetterTemplate = new OfferLetterTemplateService(sc),
            Job = new JobService(sc, jobAuth),
            Clients = new ClientService(sc, jobAuth, audit),
            Submittals = submittals,
            Hotlists = hotlists,
            Kickoff = new JobKickoffService(sc),
            JobQuestion = new JobQuestionService(sc),
            Scorecard = new ScorecardService(sc),
            Candidate = candidateService,
            Ticket = ticket,
            TicketEmail = ticketEmail,
            Interview = interview,
            SlotOffer = new InterviewSlotOfferService(sc, jobAuth, interview),
            InterviewKit = new InterviewKitService(sc),
            ScorecardSubmission = new ScorecardSubmissionService(sc, jobAuth),
            Offer = new OfferService(sc, jobAuth, audit, new OfferLetterRenderingService()),
            Application = new AnonymousApplicationService(sc, audit, integrity, new NoopIdentityVerificationService(loggerFactory.CreateLogger<NoopIdentityVerificationService>()), candidateService),
            Integrity = integrity,
            Demographic = new DemographicDataService(demographicContext, audit),
            SavedView = new SavedViewService(sc),
            Automation = new AutomationService(sc),
            Workflow = new WorkflowService(sc),
            RecordKeeping = new RecordKeepingService(sc, audit),
            Chat = new ChatChannelService(sc, new SeedSecretProtector(tenantId, options.DataProtectionKeysPath), new SeedNoChatDelivery()),
            IntegrationClients = new IntegrationClientService(sc, adminContext, new IntegrationClientCache()),
            ApiTokens = new ApiTokenService(sc, adminContext, new ApiTokenCache()),
            Messages = new MessageService(sc, jobAuth, adminContext, emailSender, serviceConfig),
            CandidateMessages = new CandidateMessageService(sc, candidateContext),
            CandidateContext = candidateContext,
        };
    }
}

/// <summary>Automation triggers are a no-op while seeding - see <see cref="SeedContext.Create"/>.</summary>
internal sealed class NoopAutomationTriggerService : IAutomationTriggerService
{
    public Task Fire(AutomationTriggerKindConstants kind, Guid? ticketId = null, Guid? candidateId = null, Guid? stageId = null, bool isAutomationOriginated = false)
        => Task.CompletedTask;
}

public sealed class SeedStatistics
{
    public int Candidates { get; set; }
    public int Tickets { get; set; }
    public int PublicApplications { get; set; }
    public int AbandonedApplications { get; set; }
    public int InterviewPanels { get; set; }
    public int ScorecardsSubmitted { get; set; }
    public int Offers { get; set; }
    public int Hires { get; set; }
    public int Emails { get; set; }
    public int Notes { get; set; }
    public int Conversations { get; set; }
    public int Messages { get; set; }
    public Dictionary<string, int> Outcomes { get; } = [];
    public void Outcome(string name) => Outcomes[name] = Outcomes.GetValueOrDefault(name) + 1;
}
