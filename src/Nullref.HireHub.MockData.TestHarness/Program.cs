using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using Nullref.HireHub.MockData;
using Nullref.HireHub.Infrastructure.ConfigurationProviders;

// Nullref.HireHub.MockData.TestHarness
//
// Console host for Nullref.HireHub.MockData's MockDataSeeder: reads configuration,
// seeds the demo tenants into a REAL Postgres database, prints the logins. All of the actual
// seeding logic lives in the MockData class library - see its AGENTS.md.
//
// Run order against a new database: Nullref.HireHub.DataStorage.Migrations first (admin schema),
// then this. DESTRUCTIVE for the demo tenants only when MockData:Purge is true (the default).

var configuration = new ConfigurationBuilder().StandardConfig(args).Build();

using var loggerFactory = LoggerFactory.Create(builder => builder
    .AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "HH:mm:ss "; })
    .SetMinimumLevel(LogLevel.Information)
    .AddFilter("Microsoft", LogLevel.Warning)
    .AddFilter("InstallerWorker", LogLevel.Warning)
    .AddFilter("Nullref.HireHub.Services", LogLevel.Warning)
    .AddFilter("Nullref.HireHub.Services.Core.Features.Email.Services.LoggingEmailSender", LogLevel.Warning));
var log = loggerFactory.CreateLogger("TestHarness");

var connectionString = configuration["ConnectionString"];
if (string.IsNullOrWhiteSpace(connectionString))
{
    log.LogCritical("ConnectionString is not configured (appsettings.json, appsettings.development.json, --ConnectionString=..., or the ConnectionString env var).");
    return 1;
}

var options = new MockDataSeederOptions
{
    ConnectionString = connectionString,
    Purge = !bool.TryParse(configuration["MockData:Purge"], out var purge) || purge,
    RandomSeed = uint.TryParse(configuration["MockData:RandomSeed"], out var seed) ? seed : 20260926,
    ResumeStoragePath = configuration["MockData:ResumeStoragePath"],
    EmailOutboxPath = configuration["MockData:EmailOutboxPath"],
    DataProtectionKeysPath = configuration["MockData:DataProtectionKeysPath"],
    // MockData:Password (appsettings, --MockData:Password=... or the MockData__Password env var) replaces the public default of every seeded
    // staff login: set it when the demo tenants live on a server that app-store reviewers can reach (documentation/mobile-app-review.md).
    Password = string.IsNullOrWhiteSpace(configuration["MockData:Password"]) ? "test123456" : configuration["MockData:Password"]!,
    OnlyTenants = (configuration["MockData:Tenants"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
};

var target = new NpgsqlConnectionStringBuilder(connectionString);
log.LogInformation("HireHub mock data -> {Host}/{Database} (purge demo tenants: {Purge}, resumes: {Resumes})",
    target.Host, target.Database, options.Purge, string.IsNullOrWhiteSpace(options.ResumeStoragePath) ? "off" : options.ResumeStoragePath);

try
{
    var stopwatch = Stopwatch.StartNew();
    var tenants = await MockDataSeeder.Seed(options, loggerFactory);

    Console.WriteLine();
    Console.WriteLine($"== Done in {stopwatch.Elapsed.TotalSeconds:N0}s ==");
    foreach (var tenant in tenants)
    {
        var s = tenant.Stats;
        Console.WriteLine();
        Console.WriteLine($"{tenant.TenantName}  ({tenant.TenantId})  - {tenant.Steps} steps in {tenant.Elapsed.TotalSeconds:N0}s");
        Console.WriteLine($"  {s.Candidates} candidates, {s.Tickets} applications ({s.PublicApplications} via career site, {s.AbandonedApplications} abandoned sessions),");
        Console.WriteLine($"  {s.InterviewPanels} interviews, {s.ScorecardsSubmitted} scorecards, {s.Offers} offers, {s.Hires} hires, {s.Emails} e-mails, {s.Notes} notes,");
        Console.WriteLine($"  {s.Conversations} message threads ({s.Messages} messages)");
        Console.WriteLine("  Outcomes: " + string.Join(", ", s.Outcomes.OrderBy(x => x.Key).Select(x => $"{x.Key} {x.Value}")));
        Console.WriteLine($"  Logins (password: {options.Password}):");
        foreach (var login in tenant.Logins)
            Console.WriteLine($"    {login.Email,-38} {login.Name,-18} {login.JobTitle}{(login.IsActive ? "" : "  [deactivated]")}");
    }

    // The plaintext API tokens exist only now (the database keeps a hash). Print them and save them to a gitignored file.
    var tokens = tenants.SelectMany(x => x.IntegrationTokens).ToList();
    if (tokens.Count > 0)
    {
        Console.WriteLine();
        Console.WriteLine("== Job-board integration API tokens (shown once; new ones every re-seed; use as 'Authorization: Bearer <token>' on the Integration API) ==");
        foreach (var token in tokens)
            Console.WriteLine($"  {token.TenantName,-20} {token.Domain,-20} {token.Token}");

        // The boards' own staff (M20). None was e-mailed; only "can sign in" ones have a password (the web login takes the e-mail and the staff password).
        Console.WriteLine();
        Console.WriteLine("== Job-board staff users (pushed through the Integration API user service; no invitations were sent) ==");
        foreach (var token in tokens)
            foreach (var user in token.Users ?? [])
                Console.WriteLine($"  {token.Domain,-20} {user.ExternalId,-9} {user.Email,-42} {user.Name,-18} {string.Join("+", user.ExternalRoles),-18} -> {string.Join(", ", user.HireHubRoles),-26}"
                    + $"{(user.IsActive ? "" : " [deactivated]")}{(user.LinkedExistingUser ? " [linked to existing staff]" : "")}{(user.CanSignIn ? " [can sign in]" : "")}");

        var tokensFile = Path.GetFullPath(configuration["MockData:TokensFile"] is { Length: > 0 } configured
            ? configured
            : Path.Combine(AppContext.BaseDirectory, "demo-integration-tokens.json"));
        await File.WriteAllTextAsync(tokensFile, JsonSerializer.Serialize(
            new { generatedAtUtc = DateTime.UtcNow, note = "Demo secrets, regenerated on every re-seed. Do not commit.", tokens },
            new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"  (also written to {tokensFile})");
    }
    return 0;
}
catch (Exception ex)
{
    log.LogCritical(ex, "Mock data seeding failed");
    return 1;
}
