namespace Nullref.HireHub.Services.Core.Tests.Features.Tenant.Services;

/// <summary>TenantSeedDataService is what every new tenant's Permission catalog + default Roles
/// come from (TenantProvisioningService calls it right after migrating a fresh tenant schema) —
/// covered directly here rather than through TenantProvisioningService.CreateTenant, which
/// also calls the DataStorage.Migrations runner and needs a real Postgres connection to do so.</summary>
public class TenantSeedDataServiceTests : TestBase
{
    [Fact]
    public void Seed_CreatesOnePermissionRowPerPermissionConstantsValue()
    {
        using var context = OpenTenantContext();

        var permissionCount = context.Permission.Count();

        Assert.Equal(Enum.GetValues<PermissionConstants>().Length, permissionCount);
    }

    [Fact]
    public void Seed_CreatesThreeBuiltInNonEditableRoles()
    {
        using var context = OpenTenantContext();

        var roles = context.Role.ToList();

        Assert.Equal(3, roles.Count);
        Assert.All(roles, x => Assert.False(x.IsEditable));
        Assert.Contains(roles, x => x.Name == "Admin");
        Assert.Contains(roles, x => x.Name == "Recruiter");
        Assert.Contains(roles, x => x.Name == "Manager");
    }

    [Fact]
    public void Seed_AdminRoleGetsEveryPermission()
    {
        using var context = OpenTenantContext();

        var adminRole = context.Role.Single(x => x.Name == "Admin");

        Assert.Equal(Enum.GetValues<PermissionConstants>().ToHashSet(), adminRole.Permissions.ToHashSet());
    }

    [Fact]
    public void Seed_CreatesExactlyOneDefaultPipeline()
    {
        using var context = OpenTenantContext();

        var pipelines = context.Pipeline.ToList();

        Assert.Single(pipelines);
        Assert.True(pipelines[0].IsDefault);
        Assert.True(pipelines[0].IsActive);
    }

    [Fact]
    public void Seed_DefaultPipelineHasSixStagesInOrderWithCorrectKinds()
    {
        using var context = OpenTenantContext();

        var stages = context.PipelineStage.OrderBy(x => x.Ordinal).ToList();

        Assert.Equal(6, stages.Count);
        Assert.Equal(new[] { "New", "Screening", "Interview", "Offer", "Hired", "Rejected" }, stages.Select(x => x.Name).ToArray());
        Assert.Equal(Enumerable.Range(0, 6), stages.Select(x => x.Ordinal));

        // Kind is what every report and automation branches on, never Name.
        Assert.Equal(StageKindConstants.Active, stages[0].Kind);
        Assert.Equal(StageKindConstants.Hired, stages[4].Kind);
        Assert.Equal(StageKindConstants.Rejected, stages[5].Kind);
    }

    [Fact]
    public void Seed_MarksTheFilteringStagesAsSelectionProcedures()
    {
        using var context = OpenTenantContext();

        var selection = context.PipelineStage.Where(x => x.IsSelectionProcedure).Select(x => x.Name).OrderBy(x => x).ToList();

        Assert.Equal(new[] { "Interview", "Offer", "Screening" }, selection);
    }

    [Fact]
    public void Seed_AdminRoleHoldsEveryPermission()
    {
        using var context = OpenTenantContext();

        var adminRole = context.Role.Single(x => x.Name == "Admin");

        Assert.Equal(Enum.GetValues<PermissionConstants>().ToHashSet(), adminRole.Permissions.ToHashSet());
        Assert.Contains(PermissionConstants.ViewRates, adminRole.Permissions);
        Assert.Contains(PermissionConstants.ManageSourceSpend, adminRole.Permissions);
    }

    [Fact]
    public void Seed_RecruiterRoleDoesNotGetManagementPermissions()
    {
        using var context = OpenTenantContext();

        var recruiterRole = context.Role.Single(x => x.Name == "Recruiter");

        Assert.DoesNotContain(PermissionConstants.ManageUsers, recruiterRole.Permissions);
        Assert.DoesNotContain(PermissionConstants.ManageRoles, recruiterRole.Permissions);
        Assert.DoesNotContain(PermissionConstants.ViewRates, recruiterRole.Permissions);
        Assert.DoesNotContain(PermissionConstants.ManageSourceSpend, recruiterRole.Permissions);
        Assert.Contains(PermissionConstants.ManageClients, recruiterRole.Permissions);
        Assert.Contains(PermissionConstants.ViewKanbanBoard, recruiterRole.Permissions);
    }
}
