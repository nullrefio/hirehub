using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.DataStorage.MigrationBase;
using Nullref.HireHub.Services.Core.Features.Tenant.Models;
using Nullref.HireHub.Services.Core.Features.Tenant.Utilities;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using DemographicInstallerWorker = Nullref.HireHub.DataStorage.DemographicDataContext.Migrations.InstallerWorker;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantInstallerWorker = Nullref.HireHub.DataStorage.TenantDataContext.Migrations.InstallerWorker;

namespace Nullref.HireHub.Services.Core.Features.Tenant.Services;

public interface ITenantProvisioningService
{
    [CommandMethod]
    Task<Guid> CreateTenant(CreateTenantModel model);
}

/// <summary>
/// Creates a brand-new HireHub tenant end to end: (1) validates the request (name/email format,
/// PasswordPolicy) and rejects a duplicate tenant-name+admin-email pair up front so a retried
/// or double-submitted signup can't silently create a second tenant, (2) inserts the Tenant row
/// in the Admin DB, (3) applies TenantDataContext migrations against that tenant's own Postgres
/// schema AND its demographic-enclave schema (by running the TenantDataContext.Migrations and
/// DemographicDataContext.Migrations InstallerWorkers in-process — the same workers the
/// DataStorage.Migrations master runner uses, without referencing that runner, TIER0-CHUNK3-SPEC.md), (4) seeds the Permission catalog + default Roles (TenantSeedDataService), (5)
/// creates the tenant's Company row and its first UserAccount (the tenant admin) with the
/// seeded "Admin" role assigned, and (6) mirrors that user into UserMapping in the Admin DB with
/// the SAME UserId, per the brief.
///
/// This is the trigger point the Angular "create tenant" page calls — reachable without a
/// pre-existing JWT by necessity (a brand-new customer has no tenant/token yet;
/// TenantController still marks it [AllowAnonymous]), but not unauthenticated-and-unchecked:
/// see the validation/duplicate-rejection above and the fixed-window rate limiter on the route
/// (RestApi/Program.cs, policy "tenant-creation").
/// </summary>
[ScopedLifetime]
public class TenantProvisioningService : AdminServiceBase, ITenantProvisioningService
{
    private static readonly Regex EmailFormat = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

    private readonly Func<Guid, DbContextOptions<TenantDataContextType>> _tenantOptionsFactory;
    private readonly ITenantSeedDataService _seedDataService;
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// BUG FIX (2026-09-21): this used to take a single, already-resolved
    /// <c>DbContextOptions&lt;TenantDataContextType&gt;</c> instead of a factory. That options
    /// instance is built by DataContextInstaller from the CALLER's ambient
    /// <c>IUserContextService.TenantId</c> at the moment TenantProvisioningService itself is
    /// constructed — which, on the actual signup route (<c>TenantController.Create</c>,
    /// [AllowAnonymous]), is always <c>Guid.Empty</c> (no tenant/caller exists yet). That options
    /// object therefore always pointed at Postgres role/schema
    /// <c>t_00000000000000000000000000000000</c> — a role that is never created — instead of the
    /// BRAND-NEW tenant id this method generates a few lines below. Every real tenant signup
    /// would migrate + seed the correct new schema (InstallerWorker uses its own
    /// correctly-scoped connection for that), then fail the moment `tenantContext` below tried
    /// to open a connection to seed data / create the Company / admin UserAccount, because the
    /// context it was using pointed at a nonexistent role. Confirmed by attempting to provision
    /// the "TestTenant" tenant end to end via the new
    /// Nullref.HireHub.MockData.TestHarness console app.
    ///
    /// Fix: take a FACTORY (registered once, cheap, no ambient ThreadStatic/HttpContext state)
    /// and resolve options for the tenant id THIS call just created, not whatever tenant (or no
    /// tenant) happened to be the caller. See DataContextInstaller for the registration.
    /// </summary>
    public TenantProvisioningService(
        ILoggerFactory loggerFactory,
        AdminDataContextType adminContext,
        Func<Guid, DbContextOptions<TenantDataContextType>> tenantOptionsFactory,
        ITenantSeedDataService seedDataService)
        : base(loggerFactory, adminContext)
    {
        _tenantOptionsFactory = tenantOptionsFactory;
        _seedDataService = seedDataService;
        _loggerFactory = loggerFactory;
    }

    public async Task<Guid> CreateTenant(CreateTenantModel model)
    {
        var tenantName = model.TenantName?.Trim() ?? string.Empty;
        var companyName = model.CompanyName?.Trim() ?? string.Empty;
        var adminEmail = model.AdminEmail?.Trim().ToLowerInvariant() ?? string.Empty;

        await Validate(tenantName, companyName, adminEmail, model.AdminFirstName, model.AdminLastName, model.AdminPassword);

        var tenant = new Nullref.HireHub.DataStorage.AdminDataContext.Entity.Tenant
        {
            Name = tenantName,
            Slug = await GenerateUniqueSlug(companyName),
        };
        AdminContext.Tenant.Add(tenant);
        await AdminContext.SaveChangesAsync();

        try
        {
            await MigrateTenant(AdminContext.Database.GetConnectionString()!, tenant.Id);
            // Demographic enclave schema (TIER0-CHUNK3-SPEC.md) - provisioned alongside the tenant
            // schema so both exist before seeding runs, same as the tenant schema itself.
            await MigrateDemographic(AdminContext.Database.GetConnectionString()!, tenant.Id);

            await using var tenantContext = TenantDataContextType.Create(_tenantOptionsFactory(tenant.Id), tenant.Id);

            await _seedDataService.Seed(tenantContext);

            var adminRole = await tenantContext.Role.SingleAsync(x => x.Name == "Admin");

            tenantContext.Company.Add(new Nullref.HireHub.DataStorage.TenantDataContext.Entity.Company { Name = companyName, LocalRadiusMiles = 50 });

            // Shared with UserAccountService.Create — see TenantUserProvisioning's doc
            // comment for why user creation is factored out here rather than duplicated inline.
            var adminUser = TenantUserProvisioning.CreateUser(
                tenantContext, AdminContext, tenant.Id,
                adminEmail, model.AdminFirstName, model.AdminLastName, model.AdminPassword,
                [adminRole.Id]);

            await tenantContext.SaveChangesAsync();

            tenant.IsCreated = true;
            await AdminContext.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            tenant.HasCreationError = true;
            tenant.CreationErrorReason = ex.Message;
            await AdminContext.SaveChangesAsync();
            throw;
        }

        return tenant.Id;
    }

    /// <summary>Applies the new tenant's TenantDataContext migrations to its own schema by running
    /// that project's InstallerWorker in-process.</summary>
    private Task MigrateTenant(string connectionString, Guid tenantId) =>
        RunInstaller(new TenantInstallerWorker(_loggerFactory).Run, connectionString, tenantId);

    /// <summary>Applies the new tenant's DemographicDataContext migrations (TIER0-CHUNK3-SPEC.md §9)
    /// to its demographic-enclave schema — a sibling InstallerWorker against a different schema.</summary>
    private Task MigrateDemographic(string connectionString, Guid tenantId) =>
        RunInstaller(new DemographicInstallerWorker(_loggerFactory).Run, connectionString, tenantId);

    // InstallerWorker.Run is synchronous, so keep it off the request thread.
    private static Task RunInstaller(Action<Dictionary<string, string>> run, string connectionString, Guid tenantId) =>
        Task.Run(() => run(new Dictionary<string, string>
        {
            [MigrationConsts.KeyConnectionString] = connectionString,
            [MigrationConsts.KeyTenantId] = tenantId.ToString(),
            [MigrationConsts.KeyRunId] = Guid.NewGuid().ToString(),
        }));

    /// <summary>TIER0-CHUNK6-SPEC.md §0 Decision 2/§3: the public, URL-safe tenant identifier a
    /// career-site request resolves against (PublicTenantResolutionMiddleware) — generated here,
    /// server-side, from CompanyName, never client-supplied. A CompanyName collision (or a
    /// SlugGenerator.Base collision after two different names strip down to the same base, e.g.
    /// "Acme!" and "Acme?") gets a "-2"/"-3"/... suffix rather than failing tenant creation.</summary>
    private async Task<string> GenerateUniqueSlug(string companyName)
    {
        var baseSlug = SlugGenerator.Base(companyName, Nullref.HireHub.DataStorage.AdminDataContext.Entity.Tenant.MaxLengthValues.Slug);

        var candidate = baseSlug;
        var suffix = 1;
        while (candidate == Features.DemoSite.Services.DemoSignInService.ReservedSlug || await AdminContext.Tenant.AsNoTracking().AnyAsync(x => x.Slug == candidate))
        {
            suffix++;
            candidate = SlugGenerator.WithSuffix(baseSlug, suffix, Nullref.HireHub.DataStorage.AdminDataContext.Entity.Tenant.MaxLengthValues.Slug);
        }

        return candidate;
    }

    private async Task Validate(string tenantName, string companyName, string adminEmail, string adminFirstName, string adminLastName, string adminPassword)
    {
        if (string.IsNullOrWhiteSpace(tenantName))
            throw new TenantValidationException("A company/tenant name is required.");
        if (tenantName.Length > Nullref.HireHub.DataStorage.AdminDataContext.Entity.Tenant.MaxLengthValues.Name)
            throw new TenantValidationException($"Tenant name must be {Nullref.HireHub.DataStorage.AdminDataContext.Entity.Tenant.MaxLengthValues.Name} characters or fewer.");

        if (string.IsNullOrWhiteSpace(companyName))
            throw new TenantValidationException("A company name is required.");
        if (companyName.Length > Nullref.HireHub.DataStorage.TenantDataContext.Entity.Company.MaxLengthValues.Name)
            throw new TenantValidationException($"Company name must be {Nullref.HireHub.DataStorage.TenantDataContext.Entity.Company.MaxLengthValues.Name} characters or fewer.");

        if (string.IsNullOrWhiteSpace(adminEmail) || !EmailFormat.IsMatch(adminEmail))
            throw new TenantValidationException("A valid admin email address is required.");
        if (adminEmail.Length > Nullref.HireHub.DataStorage.TenantDataContext.Entity.UserAccount.MaxLengthValues.Email)
            throw new TenantValidationException("Admin email is too long.");

        if (string.IsNullOrWhiteSpace(adminFirstName))
            throw new TenantValidationException("Admin first name is required.");
        if (string.IsNullOrWhiteSpace(adminLastName))
            throw new TenantValidationException("Admin last name is required.");

        var passwordError = PasswordPolicy.Validate(adminPassword);
        if (passwordError != null)
            throw new TenantValidationException(passwordError);

        var duplicateTenantName = await AdminContext.Tenant.AsNoTracking().AnyAsync(x => x.Name == tenantName);
        if (duplicateTenantName)
            throw new DuplicateTenantException($"A tenant named '{tenantName}' already exists.");

        var duplicateAdminEmail = await AdminContext.UserMapping.AsNoTracking().AnyAsync(x => x.Email == adminEmail);
        if (duplicateAdminEmail)
            throw new DuplicateTenantException($"An account with email '{adminEmail}' already exists.");
    }
}
