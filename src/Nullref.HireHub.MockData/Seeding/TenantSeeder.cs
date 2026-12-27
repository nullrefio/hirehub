using Npgsql;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>Seeds one demo tenant end to end: provisioning, setup, then the timeline of job and
/// application stories, then the finishing configuration.</summary>
public sealed class TenantSeeder(
    DemoTenantProfile profile, MockDataSeederOptions options, AdminDataContextType adminContext, ILoggerFactory loggerFactory, Rng rng)
{
    public async Task<SeededTenant> Run()
    {
        var logger = loggerFactory.CreateLogger("MockData." + profile.TenantName);
        var started = DateTime.UtcNow;
        var latest = started.AddMinutes(-10);
        var clock = new SimulationClock();
        var interceptor = new SimulatedTimeInterceptor(clock);
        var timeline = new Timeline(clock, logger, latest);
        var tenantStart = new DateTime(latest.Date.AddDays(-profile.TenantAgeDays).Ticks, DateTimeKind.Utc).AddHours(17);

        DbContextOptions<TenantDataContextType> TenantOptions(Guid tenantId)
        {
            var builder = new NpgsqlConnectionStringBuilder(options.ConnectionString) { Username = TenantDataContextType.SchemaNameFor(tenantId) };
            return new DbContextOptionsBuilder<TenantDataContextType>().UseHireHubTenantNpgsql(builder.ToString()).AddInterceptors(interceptor).Options;
        }

        // ---- 1. Provision exactly as signup does (schema + role + grants + migrations + tenant seed
        // data + company + admin user + admin-DB mapping) ----
        var admin = profile.Users.First(x => x.Role == DemoUserRole.Admin);
        logger.LogInformation("Provisioning tenant '{Tenant}' (simulated signup {At:yyyy-MM-dd})...", profile.TenantName, tenantStart);
        Guid tenantId;
        clock.Enter(tenantStart);
        try
        {
            tenantId = await new TenantProvisioningService(loggerFactory, adminContext, TenantOptions, new TenantSeedDataService()).CreateTenant(new CreateTenantModel
            {
                TenantName = profile.TenantName,
                CompanyName = profile.CompanyName,
                AdminEmail = $"{admin.FirstName}.{admin.LastName}@{profile.EmailDomain}".ToLowerInvariant(),
                AdminFirstName = admin.FirstName,
                AdminLastName = admin.LastName,
                AdminPassword = options.Password,
            });
        }
        finally { clock.Exit(); }

        await using var tenantContext = TenantDataContextType.Create(TenantOptions(tenantId), tenantId);
        // Created/ModifiedTimestamp follow the simulated clock too (ContextBase stamps them from this).
        tenantContext.CurrentDate = () => clock.IsActive ? clock.Now : DateTime.UtcNow;

        var demographicBuilder = new NpgsqlConnectionStringBuilder(options.ConnectionString) { Username = DemographicDataContextType.SchemaNameFor(tenantId) };
        await using var demographicContext = DemographicDataContextType.Create(
            new DbContextOptionsBuilder<DemographicDataContextType>().UseHireHubDemographicNpgsql(demographicBuilder.ToString()).AddInterceptors(interceptor).Options, tenantId);
        demographicContext.CurrentDate = () => clock.IsActive ? clock.Now : DateTime.UtcNow;

        var userContext = new UserContextModel { TenantId = tenantId };
        var ctx = SeedContext.Create(profile, options, rng, clock, timeline, loggerFactory, tenantId, tenantContext, demographicContext, adminContext, userContext, latest);

        // ---- 2. Tenant-wide setup ----
        logger.LogInformation("Configuring users, roles, pipelines, templates and reasons...");
        await TenantSetup.Run(ctx, tenantStart.AddMinutes(5));
        await ClientStory.Run(ctx, tenantStart.AddMinutes(90));

        // ---- 3. Plan every job and application, then run the whole history in time order ----
        foreach (var job in profile.Jobs)
        {
            var state = JobStory.Plan(ctx, job, latest);
            ctx.Jobs.Add(state);
            JobStory.Schedule(ctx, state);
        }
        var stories = StoryPlanner.Plan(ctx);
        foreach (var story in stories) story.Schedule(ctx);
        StoryPlanner.ScheduleTalentPool(ctx, tenantStart);
        StoryPlanner.ScheduleAbandonedApplications(ctx, stories);
        StoryPlanner.ScheduleBlockedAttempt(ctx);
        MessageStory.Schedule(ctx, stories);
        BoardStory.Schedule(ctx, stories);
        DuplicateStory.Schedule(ctx, stories);
        CredentialStory.Schedule(ctx, stories);
        AssignmentStory.Schedule(ctx, stories);
        SpreadStory.Schedule(ctx);
        ClearToStartStory.Schedule(ctx);
        RetentionStory.Schedule(ctx);
        FallOffStory.Schedule(ctx);
        EvaluationStory.Schedule(ctx);
        EngagementStory.Schedule(ctx, stories);
        ClientScorecardStory.Schedule(ctx);

        logger.LogInformation("Running {Jobs} job stories and {Stories} application stories through the services...", ctx.Jobs.Count, stories.Count);
        await timeline.Run(() =>
        {
            tenantContext.ChangeTracker.Clear();
            demographicContext.ChangeTracker.Clear();
        });

        // ---- 4. Configuration that only makes sense once the history exists ----
        await Finishing.Run(ctx);

        return new SeededTenant(
            profile.TenantName, tenantId,
            profile.Users.Select(x => new SeededLogin(ctx.Email(x.Key), $"{x.FirstName} {x.LastName}", x.JobTitle, x.Role.ToString(), x.IsActive)).ToList(),
            ctx.Stats, timeline.ExecutedCount, DateTime.UtcNow - started, ctx.IntegrationTokens);
    }
}

public sealed record SeededLogin(string Email, string Name, string JobTitle, string Role, bool IsActive);

public sealed record SeededTenant(string TenantName, Guid TenantId, IReadOnlyList<SeededLogin> Logins, SeedStatistics Stats, int Steps, TimeSpan Elapsed, IReadOnlyList<SeededIntegrationToken> IntegrationTokens);
