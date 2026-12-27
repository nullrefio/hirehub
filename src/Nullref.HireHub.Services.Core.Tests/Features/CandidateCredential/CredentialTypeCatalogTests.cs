using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>Chunk 70: the two default credential types that carry a role (a competency record and a background check) and how <see cref="CredentialTypeCatalog.Missing"/> treats them.</summary>
public class CredentialTypeCatalogTests
{
    [Fact]
    public void TheCatalog_HasTheCompetencyAndBackgroundCheckDefaults_JustBeforeOther()
    {
        var names = CredentialTypeCatalog.Defaults.Select(x => x.Name).ToList();

        Assert.Equal(26, names.Count);
        Assert.Equal(["Skills checklist / competency", "Background check", "Other"], names.TakeLast(3));

        var competency = CredentialTypeCatalog.Defaults.Single(x => x.Name == CredentialTypeCatalog.CompetencyName);
        Assert.Equal((CredentialCategoryConstants.Certification, true, false, false), (competency.Category, competency.RequiresExpiry, competency.RequiresNumber, competency.RequiresIssuingState));
        Assert.Equal("A skills checklist or competency assessment for your discipline, renewed every year.", competency.Description);

        var check = CredentialTypeCatalog.Defaults.Single(x => x.Name == CredentialTypeCatalog.BackgroundCheckName);
        Assert.Equal((CredentialCategoryConstants.Other, false, false, false), (check.Category, check.RequiresExpiry, check.RequiresNumber, check.RequiresIssuingState));
        Assert.Equal("The result of the pre-employment background check the agency ran.", check.Description);
    }

    [Fact]
    public void RoleOf_IsSetForTheTwoDefaultsOnly_AndIgnoresCase()
    {
        Assert.Equal(CredentialTypeRoleConstants.Competency, CredentialTypeCatalog.RoleOf("Skills checklist / competency"));
        Assert.Equal(CredentialTypeRoleConstants.BackgroundCheck, CredentialTypeCatalog.RoleOf("background CHECK"));
        Assert.Null(CredentialTypeCatalog.RoleOf("Background check consent"));
        Assert.Null(CredentialTypeCatalog.RoleOf("BLS"));
        Assert.All(CredentialTypeCatalog.Defaults.Where(x => x.Name is not ("Skills checklist / competency" or "Background check")), x => Assert.Null(CredentialTypeCatalog.RoleOf(x.Name)));
    }

    [Fact]
    public void Missing_GivesTheTwoDefaultsTheirRoles()
    {
        var rows = CredentialTypeCatalog.Missing(new HashSet<string>(), 0);

        Assert.Equal(CredentialTypeRoleConstants.Competency, rows.Single(x => x.Name == "Skills checklist / competency").Role);
        Assert.Equal(CredentialTypeRoleConstants.BackgroundCheck, rows.Single(x => x.Name == "Background check").Role);
        Assert.Equal(2, rows.Count(x => x.Role != null));
    }

    [Fact]
    public void Missing_SkipsADefaultWhoseRoleAnExistingTypeAlreadyHolds_EvenUnderAnotherName()
    {
        var existing = new HashSet<string>(CredentialTypeCatalog.Defaults.Select(x => x.Name).Where(x => x is not ("Skills checklist / competency" or "Background check")), StringComparer.OrdinalIgnoreCase)
        {
            "Our background screen",
        };

        var withRole = CredentialTypeCatalog.Missing(existing, 0, new HashSet<CredentialTypeRoleConstants> { CredentialTypeRoleConstants.BackgroundCheck });
        var withoutRoles = CredentialTypeCatalog.Missing(existing, 0);

        Assert.Equal(["Skills checklist / competency"], withRole.Select(x => x.Name));
        Assert.Equal(["Skills checklist / competency", "Background check"], withoutRoles.Select(x => x.Name));
    }

    [Fact]
    public void Missing_StillSkipsByName_AndKeepsTheSortOrderContinuing()
    {
        var all = CredentialTypeCatalog.Defaults.Select(x => x.Name).ToHashSet();
        all.Remove("Background check");

        var rows = CredentialTypeCatalog.Missing(all, 100);

        var row = Assert.Single(rows);
        Assert.Equal(("Background check", 100 + CredentialTypeCatalog.Defaults.Count - 1), (row.Name, row.SortOrder));
    }
}
