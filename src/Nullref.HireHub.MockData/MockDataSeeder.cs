using Npgsql;

namespace Nullref.HireHub.MockData;

/// <summary>
/// Seeds HireHub's demo tenants into a REAL Postgres database, entirely through the
/// Services.Core feature services - see AGENTS.md for what gets seeded and how the simulated clock
/// backdates it. Entry point for both the MockData.TestHarness console app and any future caller.
/// </summary>
public static class MockDataSeeder
{
    public static async Task<IReadOnlyList<SeededTenant>> Seed(MockDataSeederOptions options, ILoggerFactory loggerFactory)
    {
        var logger = loggerFactory.CreateLogger(typeof(MockDataSeeder).FullName!);
        var profiles = DemoTenants.All
            .Where(x => options.OnlyTenants.Count == 0 || options.OnlyTenants.Contains(x.TenantName, StringComparer.OrdinalIgnoreCase))
            .ToList();
        if (profiles.Count == 0)
            throw new ArgumentException($"No demo tenant matches OnlyTenants ({string.Join(", ", options.OnlyTenants)}). Known: {string.Join(", ", DemoTenants.All.Select(x => x.TenantName))}.");

        var adminOptions = new DbContextOptionsBuilder<AdminDataContextType>().UseHireHubAdminNpgsql(options.ConnectionString).Options;
        await using var adminContext = AdminDataContextType.Create(adminOptions);

        try
        {
            await adminContext.Tenant.AnyAsync();
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.InvalidSchemaName)
        {
            throw new InvalidOperationException("The admin schema doesn't exist yet - run Nullref.HireHub.DataStorage.Migrations against this database first.", ex);
        }

        if (options.Purge)
            await TenantPurger.Purge(adminContext, profiles.Select(x => x.TenantName).Concat(DemoTenants.LegacyTenantNames), logger);

        var results = new List<SeededTenant>();
        foreach (var profile in profiles)
        {
            var existing = await adminContext.Tenant.AsNoTracking().FirstOrDefaultAsync(x => x.Name == profile.TenantName);
            if (existing != null)
            {
                logger.LogWarning("Tenant '{Tenant}' already exists and Purge is off - leaving it untouched.", profile.TenantName);
                continue;
            }

            // One RNG per tenant, derived deterministically from the run seed and the tenant name, so
            // adding or removing a tenant never reshuffles another one's data.
            var seed = options.RandomSeed ^ (uint)profile.TenantName.Aggregate(17, (h, c) => unchecked(h * 31 + c));
            results.Add(await new TenantSeeder(profile, options, adminContext, loggerFactory, new Rng(seed)).Run());
        }
        return results;
    }
}
