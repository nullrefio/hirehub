using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.HttpOverrides;
using Nullref.Docuparse.Parsing;
using Nullref.HireHub.Communication;
using Nullref.HireHub.DocumentStorage.Services;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Hosting.Controllers;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Hosting.DataContexts;
using Nullref.HireHub.Hosting.Chat;
using Nullref.HireHub.Hosting.Email;
using Nullref.HireHub.Hosting.Exceptions;
using Nullref.HireHub.Hosting.Middleware;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.IntegrationApi.Limits;
using Nullref.HireHub.IntegrationApi.Middleware;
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

    // preserveStaticLogger: true - integration tests spin up several WebApplicationFactory hosts in
    // one process (see the identical note in RestApi/Program.cs).
    builder.Host.UseSerilog((context, services, loggerConfiguration) => loggerConfiguration
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext(),
        preserveStaticLogger: true);

    // The machine-to-machine host (Chunk 46, INTEGRATION-API-SPEC.md sections 2-3). What it must NOT have:
    // no CORS (not callable from a browser), no JWT authentication schemes (ApiToken is the only and
    // default one) and no hosted services (background work has no distributed lock and stays in RestApi).
    // Like the RestApi it DOES register every dependency of the shared Services.Core services (owner
    // decision 2026-09-30: the token resolves a single tenant, so IServiceConfiguration populates and any
    // service can be created), which also keeps DI build validation on. That no controller reaches the
    // demographic (EEO) data is enforced by the architecture tests, not by leaving it unregistered.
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

    builder.Services.AddHireHubDataContexts(builder.Configuration);
    builder.Services.AddHireHubEmailSender(builder.Configuration);   // automations (later chunks) can send email
    // Services.Core's chat services (Chunk 50b) need a webhook sender and a secret protector to be constructible. This host never posts:
    // it runs no worker, so the chat queue refuses everything here (see IChatDeliveryQueue.IsConsumerRunning).
    builder.Services.AddHireHubChat(builder.Configuration);
    builder.Services.AddApiTokenAuthentication();                    // ApiToken as the ONLY and default scheme

    // Dependencies of shared services that RestApi gets from AuthInstaller/Program.cs. No JWT scheme is added:
    // JwtSettings only lets TokenService/CandidateTokenService be constructed (nothing here issues tokens).
    builder.Services.AddSingleton(builder.Configuration.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings());
    builder.Services.AddScoped<ICandidateContextService, CandidateContextService>();
    builder.Services.AddDocuparse();

    builder.Services.AddExceptionHandler<NotFoundExceptionHandler>();
    builder.Services.AddExceptionHandler<ServiceExceptionHandler>();
    builder.Services.AddProblemDetails();

    builder.Services.AddControllers()
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        })
        .ConfigureApiBehaviorOptions(options =>
        {
            // INTEGRATION-API-SPEC.md 6.7: a body or query that fails model validation is a 422 with the stable code
            // validation_failed and the field errors, exactly like a RequestValidationException thrown by a service
            // (the [ApiController] default would be a 400 without the code).
            options.InvalidModelStateResponseFactory = context =>
            {
                var factory = context.HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.Mvc.Infrastructure.ProblemDetailsFactory>();

                // MVC's form binding turns Kestrel's "request body too large" (a multipart upload streamed past the limit) into a model
                // error, "Failed to read the request form. " + the exception's message, WITHOUT the exception: that is a 413
                // payload_too_large, not a 422 (Chunk 46f). Matching Kestrel's message is fragile, so KestrelBodyLimitTests checks it on a real server.
                if (context.ModelState.Values.SelectMany(entry => entry.Errors).Any(error =>
                        ServiceExceptionHandler.IsRequestBodyTooLarge(error.Exception)
                        || error.ErrorMessage.Contains("Request body too large", StringComparison.OrdinalIgnoreCase)))
                {
                    var tooLarge = factory.CreateProblemDetails(context.HttpContext, statusCode: StatusCodes.Status413PayloadTooLarge, detail: "The request body is too large.");
                    tooLarge.Extensions["code"] = ServiceExceptionHandler.PayloadTooLargeCode;
                    return new ObjectResult(tooLarge) { StatusCode = StatusCodes.Status413PayloadTooLarge };
                }

                var problem = factory.CreateValidationProblemDetails(context.HttpContext, context.ModelState, statusCode: StatusCodes.Status422UnprocessableEntity);
                problem.Extensions["code"] = ServiceExceptionHandler.ValidationFailedCode;
                return new UnprocessableEntityObjectResult(problem);
            };
        });

    builder.Services.AddHealthChecks();

    // Spec section 7 (Chunk 46f): per-client rate limits ("integration", "integration-upload"), the per-address failed-authentication
    // limiter and the request body limits, all from the IntegrationLimits section (defaults = the spec's numbers).
    builder.Services.AddIntegrationRateLimits(builder.Configuration);
    builder.WebHost.ConfigureKestrel(kestrel =>
    {
        // Backstop for the whole host: JSON size. RequestBodyLimitMiddleware sets the real per-request limit (multipart gets more).
        kestrel.Limits.MaxRequestBodySize = builder.Configuration.GetSection(IntegrationLimitsOptions.SectionName).Get<IntegrationLimitsOptions>()?.MaxJsonBodyBytes
            ?? new IntegrationLimitsOptions().MaxJsonBodyBytes;
        kestrel.AddServerHeader = false;
    });

    // Behind the reverse proxy on the Lightsail host (user decision 4): trust X-Forwarded-* from the
    // proxy so request logging and (later) per-IP limits see the real client address. Only loopback
    // proxies are trusted by default; add ForwardedHeadersOptions.KnownProxies/KnownNetworks for any
    // other proxy topology.
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    });

    var app = builder.Build();

    // Outermost: X-Correlation-Id is read/generated, echoed on every response and pushed into the log context of everything below,
    // including the request-completion line and any exception the handler logs (Chunk 46f).
    app.UseMiddleware<CorrelationIdMiddleware>();

    app.UseSerilogRequestLogging();

    app.UseExceptionHandler();

    app.UseForwardedHeaders();

    app.UseMiddleware<RequestBodyLimitMiddleware>();

    // Swagger in every environment: the documentation is public, the data is not.
    app.UseSwagger();
    app.UseSwaggerUI();

    // Before authentication: an address that already failed too often is refused without a token lookup, and a 401 below counts as a failure.
    app.UseMiddleware<FailedAuthenticationLimiterMiddleware>();
    app.UseAuthentication();
    // Explicit on purpose. WebApplication adds UseAuthorization itself, at the START of the pipeline, when the app does not call it; the
    // endpoint's [Authorize(ApiToken)] challenge (the 401 for a missing or bad token) then runs before the correlation-id,
    // failed-authentication and body-limit middlewares above and none of them would see it (found in Chunk 46f).
    app.UseAuthorization();
    app.UseApiTokenContext("/api");
    app.UseIntegrationClientContext();   // 403 token_not_bound_to_client / integration_client_inactive (spec section 4)
    app.UseRateLimiter();                // per integration client (spec section 7); after the client is known

    app.MapHealthChecks("/health").AllowAnonymous();
    app.MapControllers();

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Nullref.HireHub.IntegrationApi terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

/// <summary>Exposed for WebApplicationFactory-based integration tests (Nullref.HireHub.IntegrationApi.Tests).</summary>
public partial class Program;
