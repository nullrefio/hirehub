using System.Reflection;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Nullref.Docuparse.Parsing;
using Nullref.HireHub.Communication;
using Nullref.HireHub.DocumentStorage.Services;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Hosting.Controllers;
using Nullref.HireHub.Hosting.BackgroundServices;
using Nullref.HireHub.Hosting.Chat;
using Nullref.HireHub.Hosting.DataContexts;
using Nullref.HireHub.Hosting.Email;
using Nullref.HireHub.Hosting.Middleware;
using Nullref.HireHub.Hosting.Exceptions;
using Nullref.HireHub.MobileApi.Controllers.Auth;
using Nullref.HireHub.MobileApi.Controllers.Candidate;
using Nullref.HireHub.MobileApi.Controllers.Recruiter;
using Nullref.HireHub.MobileApi.Options;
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

    // preserveStaticLogger: true - integration tests spin up several WebApplicationFactory hosts in one process
    // (see the identical note in RestApi/Program.cs).
    builder.Host.UseSerilog((context, services, loggerConfiguration) => loggerConfiguration
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext(),
        preserveStaticLogger: true);

    // The mobile host (MOBILE-APP-PLAN.md section 2). Like the IntegrationApi it registers every dependency of the shared
    // Services.Core services, and what it must NOT have: no CORS (a native app needs none) and none of the RestApi's hosted services
    // (background work has no distributed lock and stays in the RestApi; this host only writes rows that RestApi's workers act on).
    // The one exception is the candidate sign-in email worker below: its queue is in-process and it needs no lock.
    // Its own installers (AuthInstaller: JWT schemes + the fallback authorization policy, SwaggerVersioningInstaller) are found by the scan.
    builder.Services.InstallServicesAllAssemblies(
        builder.Configuration,
        Assembly.GetExecutingAssembly()
            .ToAssemblies()
            .Include<ITokenService>()
            .Include<IServiceConfiguration>()
            .Include<IEmailService>()
            .Include<IDocumentStorageService>()
            // GeoInstaller: IZipCentroids (embedded Census ZCTA centroids, Chunk 68a).
            .Include<IZipCentroids>());

    builder.Services.AddHireHubDataContexts(builder.Configuration);
    builder.Services.AddHireHubEmailSender(builder.Configuration);
    builder.Services.AddHireHubChat(builder.Configuration);   // only so the container builds; this host runs no chat worker
    builder.Services.AddDocuparse();

    // Drains the in-process queue that auth/candidate/request-link fills (the same worker the RestApi runs for the website), so the response time
    // never tells whether an email matched. Defined in Hosting, not in this assembly: the host itself defines no hosted service.
    builder.Services.AddHostedService<CandidateLinkBackgroundService>();

    builder.Services.Configure<MobileAppOptions>(builder.Configuration.GetSection(MobileAppOptions.SectionName));

    builder.Services.AddExceptionHandler<NotFoundExceptionHandler>();
    builder.Services.AddExceptionHandler<ServiceExceptionHandler>();
    builder.Services.AddProblemDetails();

    builder.Services.AddControllers()
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        });

    builder.Services.AddHealthChecks();

    // Rate limits are partitioned per client address (X-Forwarded-For is trusted below, so this is the phone, not nginx).
    // staff-login: 10/min per address, on top of the per-email lockout (10 failures in 15 min) in MobileAuthService.
    // mobile-refresh: 30/min per address.
    // candidate-auth: 10/min per address for the candidate sign-in calls (the website's limit); the per-email throttle of 3 links per 15 minutes is the sender's.
    // referral-create: 10/min per address for making referral links; the per-candidate cap (20 a day) is the service's.
    // candidate-qr: 20/min per address for fetching the "My QR" code; badge-scan: 60/min per address for resolving a scanned code (a code is 60 bits, so guessing is hopeless; this stops hammering).
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

        options.AddPolicy(AuthController.StaffLoginPolicy, httpContext => PerAddress(httpContext, 10));
        options.AddPolicy(AuthController.RefreshPolicy, httpContext => PerAddress(httpContext, 30));
        options.AddPolicy(CandidateAuthController.CandidatePolicy, httpContext => PerAddress(httpContext, 10));
        options.AddPolicy(CandidateReferralsController.CreatePolicy, httpContext => PerAddress(httpContext, 10));
        options.AddPolicy(CandidateQrController.Policy, httpContext => PerAddress(httpContext, 20));
        options.AddPolicy(RecruiterBadgeScanController.Policy, httpContext => PerAddress(httpContext, 60));

        static RateLimitPartition<string> PerAddress(HttpContext httpContext, int permitLimit)
            => RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
    });

    builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);

    // Behind the shared nginx on the Lightsail host: trust X-Forwarded-* from loopback proxies (default) so logging and per-IP limits see the real client.
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    });

    var app = builder.Build();

    // Same order as the RestApi (no CORS): logging, exception handler, forwarded headers, swagger, authentication,
    // the context middlewares, authorization, rate limiter, endpoints.
    app.UseSerilogRequestLogging();

    app.UseExceptionHandler();

    app.UseForwardedHeaders();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.UseAuthentication();

    // The candidate context middleware guards "/api/v1/candidate" (CandidateBearer only; a staff token is a 401 there). The staff context
    // middlewares then turn a validated staff token into the tenant and user of the request: user federation (UserMapping + active account, cached
    // 1 minute), tenant id, user context. Federation skips only swagger and the favicon here: unlike the RestApi, "/api/v1/auth" is not skipped
    // because logout lives there and needs its tenant (the anonymous login and refresh carry no token, so federation does nothing for them anyway).
    app.UseCandidateContext();
    // Sign-out, push registration, the notification inbox and its preferences are shared by both sides: a candidate token is recognised there too (tolerantly, a staff token passes through).
    app.UseSharedCandidateContext("/api/v1/auth/logout", "/api/v1/devices", "/api/v1/notifications", "/api/v1/notification-preferences");
    app.UseUserFederation("/swagger", "/favicon.ico");
    app.UseTenantIdContext();
    app.UseUserContext();

    app.UseAuthorization();

    app.UseRateLimiter();

    app.MapHealthChecks("/health").AllowAnonymous();
    app.MapControllers();

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Nullref.HireHub.MobileApi terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

/// <summary>Exposed for WebApplicationFactory-based integration tests (Nullref.HireHub.MobileApi.Tests).</summary>
public partial class Program;
