using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.Tenant.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>The credential-type lookup: the medical defaults (a new tenant has them from the seed, an older one gets them on first use), tenant edits and the never-delete rule.</summary>
public class CredentialTypeServiceTests : CredentialTestBase
{
    [Fact]
    public void TheDefaultCatalog_CoversThePlansMedicalTypes_WithTheDefaultReminderSchedule()
    {
        var names = CredentialTypeCatalog.Defaults.Select(x => x.Name).ToList();

        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var expected in new[] { "BLS", "ACLS", "PALS", "NRP", "TNCC", "DEA registration", "Board certification", "Compact (NLC) licence", "Fit test (N95)", "Driver's licence", "Other",
                     "TB test (PPD or QuantiFERON)", "MMR immunisation", "Hepatitis B immunisation", "Varicella immunisation", "Tdap immunisation", "Influenza (flu) vaccination", "COVID-19 vaccination" })
            Assert.Contains(expected, names);
        Assert.Contains(names, x => x.StartsWith("State licence", StringComparison.Ordinal));
        Assert.Contains(names, x => x.StartsWith("Controlled substance", StringComparison.Ordinal));
        Assert.All(CredentialTypeCatalog.Defaults, x => Assert.Equal([60, 30, 14, 7, 0], x.ReminderDays));
    }

    [Fact]
    public async Task ANewTenantHasTheDefaultsFromTheSeed_AndEnsureDefaultsAddsNothing()
    {
        using (var context = OpenTenantContext())
            Assert.Equal(CredentialTypeCatalog.Defaults.Count, context.CredentialType.Count());

        Assert.Equal(0, await BuildTypes().EnsureDefaults());
    }

    [Fact]
    public async Task AnOlderTenantWithNoTypes_GetsTheDefaultsTheFirstTimeTheyAreListed_OnceOnly()
    {
        using (var context = OpenTenantContext())
        {
            context.CredentialType.RemoveRange(context.CredentialType);
            context.SaveChanges();
        }

        var first = await BuildTypes().List(false);
        var second = await BuildTypes().List(false);

        Assert.Equal(CredentialTypeCatalog.Defaults.Count, first.Items.Count);
        Assert.Equal(first.Items.Select(x => x.Id), second.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task ATenantThatChangedItsTypes_IsNeverRefilledWithTheDefaults()
    {
        using (var context = OpenTenantContext())
        {
            context.CredentialType.RemoveRange(context.CredentialType);
            context.CredentialType.Add(new TenantEntity.CredentialType { Name = "Only ours", SortOrder = 1 });
            context.SaveChanges();
        }

        var types = (await BuildTypes().List(true)).Items;

        Assert.Equal(["Only ours"], types.Select(x => x.Name));
    }

    [Fact]
    public async Task CreateAndUpdate_NormalizeTheSchedule_RefuseADuplicateName_AndNeverDelete()
    {
        var created = await BuildTypes().Create(new SaveCredentialTypeModel
        {
            Name = "  Radiation badge  ", Category = CredentialCategoryConstants.Other, RequiresExpiry = true, ReminderDays = [7, 30, 30, -5, 9999, 0, 60],
        });

        Assert.Equal("Radiation badge", created.Name);
        Assert.Equal([60, 30, 7, 0], created.ReminderDays);
        var last = (await BuildTypes().List(false)).Items.Last();
        Assert.Equal(created.Id, last.Id);

        await Assert.ThrowsAsync<ConflictException>(() => BuildTypes().Create(new SaveCredentialTypeModel { Name = "Radiation badge" }));
        await Assert.ThrowsAsync<ConflictException>(() => BuildTypes().Update(TypeId(Bls), new SaveCredentialTypeModel { Name = "Radiation badge" }));

        var updated = await BuildTypes().Update(created.Id, new SaveCredentialTypeModel { Name = "Radiation badge", IsActive = false, RequiresNumber = true });
        Assert.False(updated.IsActive);
        Assert.True(updated.RequiresNumber);
        Assert.DoesNotContain(created.Id, (await BuildTypes().List(false)).Items.Select(x => x.Id));
        Assert.Contains(created.Id, (await BuildTypes().List(true)).Items.Select(x => x.Id));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildTypes().Update(Guid.NewGuid(), new SaveCredentialTypeModel { Name = "x" }));
    }

    [Fact]
    public async Task TheSeedServiceInstallsTheDefaultsForANewTenant()
    {
        var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<TenantDataContextType>().UseInMemoryDatabase($"seed-{Guid.NewGuid():N}").Options;
        using var context = TenantDataContextType.Create(options, Guid.NewGuid());

        await new TenantSeedDataService().Seed(context);

        Assert.Equal(CredentialTypeCatalog.Defaults.Select(x => x.Name).Order(), context.CredentialType.Select(x => x.Name).ToList().Order());
    }

    [Fact]
    public async Task UpdateRole_SetsAndClearsWhatTheTypeProves_AndAnUnknownIdIs404()
    {
        var id = TypeId(Bls);

        var set = await BuildTypes().UpdateRole(id, new SetCredentialTypeRoleModel { Role = CredentialTypeRoleConstants.Competency });
        Assert.Equal(CredentialTypeRoleConstants.Competency, set.Role);
        Assert.Equal(CredentialTypeRoleConstants.Competency, (await BuildTypes().List(false)).Items.Single(x => x.Id == id).Role);

        var cleared = await BuildTypes().UpdateRole(id, new SetCredentialTypeRoleModel { Role = null });
        Assert.Null(cleared.Role);
        Assert.Null((await BuildTypes().List(false)).Items.Single(x => x.Id == id).Role);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildTypes().UpdateRole(Guid.NewGuid(), new SetCredentialTypeRoleModel { Role = CredentialTypeRoleConstants.BackgroundCheck }));
    }

    [Fact]
    public async Task UpdatingAType_KeepsItsRole_BecauseTheSaveModelDoesNotCarryOne()
    {
        var id = TypeId(Bls);
        await BuildTypes().UpdateRole(id, new SetCredentialTypeRoleModel { Role = CredentialTypeRoleConstants.BackgroundCheck });

        var updated = await BuildTypes().Update(id, new SaveCredentialTypeModel { Name = Bls, Category = CredentialCategoryConstants.Certification, ReminderDays = [30] });

        Assert.Equal(CredentialTypeRoleConstants.BackgroundCheck, updated.Role);
    }

    [Fact]
    public async Task TheSeededRoleTypes_AreListedWithTheirRoles_AndNoOtherDefaultHasOne()
    {
        var items = (await BuildTypes().List(true)).Items;

        Assert.Equal(CredentialTypeRoleConstants.Competency, items.Single(x => x.Name == "Skills checklist / competency").Role);
        Assert.Equal(CredentialTypeRoleConstants.BackgroundCheck, items.Single(x => x.Name == "Background check").Role);
        Assert.Equal(2, items.Count(x => x.Role != null));
    }
}
