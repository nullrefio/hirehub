namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Removes demo tenants completely: both Postgres schemas (tenant + demographic), both same-named
/// roles, the tenant's UserMapping rows and its Tenant row. Only ever called with the seeder's own
/// tenant names - never touches any other tenant. This is the one place the MockData project runs
/// raw SQL: there is no service for "delete a tenant" (and a real product shouldn't have one this
/// blunt). Identifiers are built from Guids only, never from user input.
/// </summary>
public static class TenantPurger
{
    public static async Task Purge(AdminDataContextType adminContext, IEnumerable<string> tenantNames, ILogger logger)
    {
        var names = tenantNames.ToList();
        var tenants = await adminContext.Tenant.Where(x => names.Contains(x.Name)).ToListAsync();
        foreach (var tenant in tenants)
        {
            logger.LogInformation("Purging demo tenant '{Tenant}' ({TenantId})...", tenant.Name, tenant.Id);
            foreach (var schema in new[] { TenantDataContextType.SchemaNameFor(tenant.Id), DemographicDataContextType.SchemaNameFor(tenant.Id) })
            {
#pragma warning disable EF1002 // identifiers are derived from a Guid, not user input
                await adminContext.Database.ExecuteSqlRawAsync($"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE;");
                await adminContext.Database.ExecuteSqlRawAsync(
                    $"DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{schema}') THEN EXECUTE 'DROP OWNED BY \"{schema}\"'; EXECUTE 'DROP ROLE \"{schema}\"'; END IF; END $$;");
#pragma warning restore EF1002
            }

            // API tokens live in the ADMIN database (no foreign key to the tenant schema, which the DROP SCHEMA above just removed), so
            // they must be deleted explicitly or a re-seed would leave dead tokens pointing at vanished integration clients.
            adminContext.ApiToken.RemoveRange(await adminContext.ApiToken.Where(x => x.TenantId == tenant.Id).ToListAsync());
            adminContext.UserMapping.RemoveRange(await adminContext.UserMapping.Where(x => x.TenantId == tenant.Id).ToListAsync());
            adminContext.Tenant.Remove(tenant);
            await adminContext.SaveChangesAsync();
        }
        adminContext.ChangeTracker.Clear();
    }
}
