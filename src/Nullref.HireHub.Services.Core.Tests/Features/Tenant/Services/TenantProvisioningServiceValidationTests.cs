using Nullref.HireHub.Services.Core.Features.Tenant.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Tenant.Services;

/// <summary>
/// Covers TenantProvisioningService's Phase 2 validation/duplicate-rejection, which all runs
/// BEFORE it ever calls the DataStorage.Migrations runner (which needs a real Postgres
/// connection this test suite doesn't have) — so the failure paths are fully testable here even
/// though a true happy-path CreateTenant is not.
/// </summary>
public class TenantProvisioningServiceValidationTests : TestBase
{
    private static CreateTenantModel ValidModel() => new()
    {
        TenantName = $"Acme {Guid.NewGuid():N}",
        CompanyName = "Acme Corp",
        AdminEmail = $"admin-{Guid.NewGuid():N}@acme.test",
        AdminFirstName = "Ada",
        AdminLastName = "Lovelace",
        AdminPassword = "correct-horse-9",
    };

    private TenantProvisioningService GetProvisioningService()
        => GetAdminService<TenantProvisioningService>((Func<Guid, DbContextOptions<TenantDataContextType>>)(_ => TenantOptions), new TenantSeedDataService());

    [Theory]
    [InlineData("", "A valid admin email address is required.")]
    [InlineData("not-an-email", "A valid admin email address is required.")]
    public async Task CreateTenant_RejectsMalformedAdminEmail(string email, string expectedMessageStart)
    {
        var model = ValidModel();
        model.AdminEmail = email;
        var service = GetProvisioningService();

        var ex = await Assert.ThrowsAsync<TenantValidationException>(() => service.CreateTenant(model));
        Assert.StartsWith(expectedMessageStart, ex.Message);
    }

    [Theory]
    [InlineData("short1")]      // below MinimumLength
    [InlineData("noDigitsHere")] // no digit
    [InlineData("1234567890")]  // no letter
    public async Task CreateTenant_RejectsPasswordFailingPolicy(string password)
    {
        var model = ValidModel();
        model.AdminPassword = password;
        var service = GetProvisioningService();

        await Assert.ThrowsAsync<TenantValidationException>(() => service.CreateTenant(model));
    }

    [Fact]
    public async Task CreateTenant_RejectsMissingCompanyName()
    {
        var model = ValidModel();
        model.CompanyName = "   ";
        var service = GetProvisioningService();

        await Assert.ThrowsAsync<TenantValidationException>(() => service.CreateTenant(model));
    }

    [Fact]
    public async Task CreateTenant_RejectsDuplicateTenantName()
    {
        var existingName = $"Acme {Guid.NewGuid():N}";
        using (var adminContext = OpenAdminContext())
        {
            adminContext.Tenant.Add(new AdminEntity.Tenant { Name = existingName, Slug = $"acme-{Guid.NewGuid():N}" });
            adminContext.SaveChanges();
        }

        var model = ValidModel();
        model.TenantName = existingName;
        var service = GetProvisioningService();

        await Assert.ThrowsAsync<DuplicateTenantException>(() => service.CreateTenant(model));
    }

    [Fact]
    public async Task CreateTenant_RejectsDuplicateAdminEmail_IdempotentSafeAgainstDoubleSubmit()
    {
        var existingEmail = $"taken-{Guid.NewGuid():N}@acme.test";
        using (var adminContext = OpenAdminContext())
        {
            adminContext.UserMapping.Add(new AdminEntity.UserMapping(Guid.NewGuid()) { TenantId = Guid.NewGuid(), Email = existingEmail });
            adminContext.SaveChanges();
        }

        var model = ValidModel();
        model.AdminEmail = existingEmail.ToUpperInvariant(); // case-insensitive: same email, different casing
        var service = GetProvisioningService();

        await Assert.ThrowsAsync<DuplicateTenantException>(() => service.CreateTenant(model));
    }
}
