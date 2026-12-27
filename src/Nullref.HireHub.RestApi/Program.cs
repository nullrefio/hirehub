using System.Reflection;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Nullref.Docuparse.Parsing;
using Nullref.HireHub.Communication;
using Nullref.HireHub.DocumentStorage.Services;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Hosting.Controllers;
using Nullref.HireHub.Hosting.Chat;
using Nullref.HireHub.Hosting.DataContexts;
using Nullref.HireHub.Hosting.DistributedLock;
using Nullref.HireHub.Hosting.Email;
using Nullref.HireHub.Hosting.Exceptions;
using Nullref.HireHub.Hosting.BackgroundServices;
using Nullref.HireHub.RestApi.BackgroundServices;
using Nullref.HireHub.RestApi.Controllers;
using Nullref.HireHub.Hosting.Middleware;
using Nullref.HireHub.Hosting.Push;
using Nullref.HireHub.RestApi.Middleware;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Models;
using Serilog;

[assembly: ApiConventionType(typeof(DefaultApiResponses))]

// Bootstrap logger: catches startup failures (config, DI, Kestrel binding) that happen before
// UseSerilog below can read the "Serilog" section out of appsettings.json.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // preserveStaticLogger: true — integration tests spin up multiple WebApplicationFactory
    // hosts (one Program.cs run each) in the same test process for isolation. Without this,
    // every host after the first calls Log.Logger's setter again, which freezes the
    // ReloadableLogger a second time and throws "The logger is already frozen", surfacing to
    // callers as "The entry point exited without ever building an IHost."
    builder.Host.UseSerilog((context, services, loggerConfiguration) => loggerConfiguration
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext(),
        preserveStaticLogger: true);

    builder.Services.InstallServicesAllAssemblies(
        builder.Configuration,
        Assembly.GetExecutingAssembly()
            .ToAssemblies()
            .Include<ITokenService>()
            // ServiceConfiguration/ServiceBase live in Services.Models; EmailService + its installer in Communication.
            .Include<IServiceConfiguration>()
            .Include<IEmailService>()
            // DocumentStorageInstaller: the FakeAws fake/real S3 switch + IDocumentStorageService.
            .Include<IDocumentStorageService>()
            // GeoInstaller: IZipCentroids (embedded Census ZCTA centroids, Chunk 68a).
            .Include<IZipCentroids>());

    // Shared plumbing from Nullref.HireHub.Hosting (Chunk 46a). These were IServiceInstallers in this
    // project; as plain extension methods each host now says exactly what it registers (the
    // IntegrationApi passes includeDemographic: false).
    builder.Services.AddHireHubDataContexts(builder.Configuration);
    builder.Services.AddHireHubEmailSender(builder.Configuration);
    // Postgres advisory locks so only one RestApi instance runs a given tenant's weekly digests per tick (AutomationPollingBackgroundService).
    builder.Services.AddHireHubDistributedLock(builder.Configuration);

    // Registers Nullref.Docuparse.Parsing.IResumeDocumentParser (TIER0-CHUNK8-SPEC.md §0/§1) —
    // called directly here even though it likely also flows transitively via the Services.Core
    // project reference, matching this repo's existing practice of referencing what a project
    // directly calls. ResumeParsingService takes IResumeDocumentParser via constructor
    // injection, never the static ResumeDocumentParser.Default singleton, so tests can fake it.
    builder.Services.AddDocuparse();

    // TIER0-CHUNK17-SPEC.md §5 -- this codebase's first AddHostedService registration (flagged
    // explicitly in RestApi/AGENTS.md per the spec's own §11 instruction).
    builder.Services.AddHostedService<AutomationPollingBackgroundService>();

    // CANDIDATE-HUB-PLAN.md §2.2 / D1 -- drains the candidate magic-link queue after the HTTP response
    // has been sent, so request-link's response time cannot reveal whether an email matched.
    builder.Services.AddHostedService<CandidateLinkBackgroundService>();

    // Chunk 50b -- Slack / Teams notifications. The sender, the secret protector and the named "chat-webhooks" HTTP client (the repo's
    // first IHttpClientFactory use) come from Hosting so both hosts can build the container; the worker that drains the in-memory
    // queue is RestApi-only, so no chat call is ever made on a request thread. Like the other workers it must run in exactly one
    // host (no distributed lock, no outbox: posts queued at a restart are lost).
    builder.Services.AddHireHubChat(builder.Configuration);
    builder.Services.AddHostedService<ChatNotificationBackgroundService>();

    // M5 -- mobile push (MOBILE-APP-PLAN.md 7.3/7.4). The sender is FCM when Firebase:ServiceAccountJson is set, otherwise a logging fake. The dispatcher (5 s) pushes
    // Pending notification rows; the scheduler (1 min) raises InterviewSoon/InterviewReminder and sends the held-back message emails. RestApi only, one instance (no lock).
    builder.Services.AddHireHubPush(builder.Configuration);
    builder.Services.AddHostedService<PushDispatchBackgroundService>();
    builder.Services.AddHostedService<PushSchedulerBackgroundService>();

    // M13 -- the daily credential-expiry reminders (MOBILE-APP-PLAN.md 6.3): candidate push (+email without push), recruiter digest. M14 -- the daily "Is this still right?" availability nudge (6.4). Both idempotent; RestApi only, one instance (no lock).
    builder.Services.AddHostedService<CredentialExpiryBackgroundService>();
    builder.Services.AddHostedService<AvailabilityReminderBackgroundService>();
    // M15 -- the weekly "new jobs that match you" digest (6.5), preference-controlled and idempotent through the notification rows themselves. Same rules.
    builder.Services.AddHostedService<JobMatchDigestBackgroundService>();
    // M17 -- the referral sweep (11 phase 3): Applied -> Hired when the application is hired (the referrer is told), unused links expire. Idempotent; same rules.
    builder.Services.AddHostedService<ReferralBackgroundService>();

    // Maps EntityNotFoundException/KeyNotFoundException to 404 (see NotFoundExceptionHandler).
    builder.Services.AddExceptionHandler<NotFoundExceptionHandler>();

    // Maps ForbiddenException to 403 and RequestValidationException to 422 (see ServiceExceptionHandler).
    builder.Services.AddExceptionHandler<ServiceExceptionHandler>();
    builder.Services.AddProblemDetails();

    builder.Services.AddControllers()
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        });

    // CORS for the website dev server
    builder.Services.AddCors(options =>
    {
        options.AddDefaultPolicy(policy =>
            policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
    });

    // Fixed-window limiter on tenant self-service signup (RestApi/Controllers/TenantController.cs) —
    // the one endpoint a caller can hit with no credentials at all, so it needs its own throttle
    // rather than relying on auth to keep it from being hammered.
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.AddFixedWindowLimiter("tenant-creation", limiterOptions =>
        {
            limiterOptions.PermitLimit = 5;
            limiterOptions.Window = TimeSpan.FromMinutes(1);
            limiterOptions.QueueLimit = 0;
        });

        // The public career-site routes (TIER0-CHUNK6-SPEC.md) are the API's first fully
        // anonymous, unauthenticated GET surface and a natural scraping target — same
        // "no credentials at all" reasoning as "tenant-creation" above, just a looser window
        // since these are cheap reads, not a provisioning operation.
        // Partitioned per client address (49a): the careers widget puts these two GETs on customers' own
        // pages, so one popular page must not use up a single window shared by every visitor of every
        // tenant. Behind a reverse proxy, forwarded-headers middleware must supply the real client address.
        options.AddPolicy("public-career-site", httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 60,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

        // The public application flow (TIER0-CHUNK7-SPEC.md) is anonymous like
        // "public-career-site" above, but WRITES (Submit, resume upload, funnel events) rather
        // than only reading — a spam/abuse target in a way a read-only feed is not, so it gets
        // its own tighter policy rather than reusing that one (Decision 10). Same global-default-
        // partition shape as both policies above (this repo has never used a per-IP
        // PartitionedRateLimiter anywhere — confirmed by inspecting both existing
        // AddFixedWindowLimiter calls before adding this one), not a new partitioning strategy.
        // Partitioned per client address (NOT one window shared by every candidate of every tenant,
        // which refused applications under light load). A single application makes several calls
        // (apply, resume upload, funnel events), so the per-client allowance is deliberately roomy.
        // Behind a reverse proxy, forwarded-headers middleware must be configured so this sees the
        // real client address rather than the proxy's.
        options.AddPolicy("public-application", httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

        // Candidate magic-link sign-in (CANDIDATE-HUB-PLAN.md §2.2): request-link can cause an outbound
        // email and verify hands out sessions, so it is much tighter than "public-application". Also
        // partitioned per client address -- deliberately NOT the single global window the
        // "tenant-creation"/"public-career-site" policies share.
        options.AddPolicy("candidate-auth", httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

        // Demo-only sign-in-page candidate links (PublicCandidateAuthController.GetDemoLinks): mints real
        // single-use candidate tokens, so it is limited per client address like "candidate-auth" but looser,
        // since the page's Refresh button calls it repeatedly. The endpoint itself is 404 unless
        // DemoSite:CandidateLinksEnabled is true. (Restored 2026-09-30 after Chunk 46a's Program.cs rewrite dropped it.)
        options.AddPolicy("candidate-auth-demo-links", httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

        // DEMO SITE ONLY staff pick-and-click sign-in (Chunk 47): mints real staff tokens, so 20/min per client
        // address. The endpoints are 404 unless DemoSite:StaffLoginsEnabled is true.
        options.AddPolicy("demo-staff-login", httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));


        // One-click staff email actions (Chunk 51): anonymous, and each call can change an offer or move a candidate, so 20 a
        // minute per client address. A token is 256 bits, so this only has to stop hammering, not guessing.
        options.AddPolicy("staff-action", httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
    });

    var app = builder.Build();

    app.UseSerilogRequestLogging();

    app.UseExceptionHandler();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.UseCors();

    app.UseAuthentication();
    app.UseCandidateContext();
    app.UseUserFederation();
    app.UseTenantIdContext();
    app.UsePublicTenantResolution();
    app.UseUserContext();

    app.UseAuthorization();

    app.UseRateLimiter();

    app.MapControllers();

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Nullref.HireHub.RestApi terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

/// <summary>Exposed for WebApplicationFactory-based integration tests (WebsiteApi.Tests, once added).</summary>
public partial class Program;
