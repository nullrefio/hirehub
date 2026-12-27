using Nullref.HireHub.Services.Core.Features.Automation.Models;
using Nullref.HireHub.Services.Core.Features.Automation.Services;
using Nullref.HireHub.Services.Core.Features.Company.Models;
using Nullref.HireHub.Services.Core.Features.Company.Services;
using Nullref.HireHub.Services.Core.Features.CustomField.Services;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Services;
using Nullref.HireHub.Services.Core.Features.Pipeline.Models;
using Nullref.HireHub.Services.Core.Features.Pipeline.Services;
using Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;
using Nullref.HireHub.Services.Core.Features.Role.Services;
using Nullref.HireHub.Services.Core.Features.SavedView.Services;
using Nullref.HireHub.Services.Core.Features.StarterSetup.Models;
using Nullref.HireHub.Services.Core.Features.StarterSetup.Services;
using Nullref.HireHub.Services.Core.Features.StarterSetup.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.StarterSetup;

/// <summary>The starter wizard's steps against the real feature services on the in-memory tenant database.</summary>
public class StarterSetupServiceTests : TestBase
{
    private StarterSetupService Service()
    {
        // The company row a real signup creates; the policies step reads and updates it.
        using (var context = TenantDataContextType.Create(TenantOptions, TenantId))
        {
            if (!context.Company.Any())
            {
                context.Company.Add(new TenantEntity.Company { Name = "Acme Staffing", Headline = "Keep me" });
                context.SaveChanges();
            }
        }

        return GetService<StarterSetupService>(
            GetService<CompanyService>(),
            GetService<RoleService>(),
            GetService<EmailTemplateService>(),
            GetService<OutcomeReasonService>(),
            GetService<OfferDeclineReasonService>(),
            GetService<OfferLetterTemplateService>(),
            GetService<CustomFieldService>(),
            GetService<PipelineService>(),
            GetService<AutomationService>(),
            GetService<SavedViewService>());
    }

    private static StarterSelectionModel DefaultSelection() => new()
    {
        Policies = StarterCatalog.Policies.ToDictionary(x => x.Key, x => x.DefaultOn),
        RoleKeys = StarterCatalog.Roles.Where(x => x.DefaultChecked).Select(x => x.Key).ToList(),
        PipelineKeys = [PipelineTemplateCatalog.MedicalPhysician, PipelineTemplateCatalog.MedicalLocum, PipelineTemplateCatalog.MedicalNursing],
        DefaultPipelineKey = PipelineTemplateCatalog.MedicalPhysician,
        GroupKeys = StarterCatalog.Groups.Select(x => x.Key).ToList(),
    };

    private async Task<List<StarterStepResultModel>> RunAll(StarterSetupService service, StarterSelectionModel selection)
    {
        var results = new List<StarterStepResultModel>();
        foreach (var step in StarterCatalog.Steps)
            results.Add(await service.RunStep(step, selection));
        return results;
    }

    private TenantDataContextType Open() => TenantDataContextType.Create(TenantOptions, TenantId);

    [Fact]
    public async Task GetOptions_ReturnsThePoliciesRolesAndGroupsOfTheCatalog()
    {
        var options = await Service().GetOptions();

        Assert.Equal(StarterCatalog.Policies.Select(x => x.Key), options.Policies.Select(x => x.Key));
        Assert.Equal(StarterCatalog.Roles.Select(x => x.Key), options.Roles.Select(x => x.Key));
        Assert.Equal(StarterCatalog.Groups.Select(x => x.Key), options.Groups.Select(x => x.Key));
    }

    [Fact]
    public async Task AllTenSteps_WithTheDefaultSelection_InstallEverythingAndReportCounts()
    {
        var service = Service();

        var results = await RunAll(service, DefaultSelection());

        Assert.Equal(StarterCatalog.Steps, results.Select(x => x.Step));
        Assert.All(results, x => Assert.False(string.IsNullOrWhiteSpace(x.Message)));
        Assert.All(results.Where(x => x.Step is not ("policies" or "credentials")), x => Assert.True(x.Created > 0, $"{x.Step} created nothing"));
        Assert.All(results.Where(x => x.Step is not ("policies" or "credentials" or "reasons")), x => Assert.Equal(0, x.Skipped));
        Assert.Equal(7, results.Single(x => x.Step == "reasons").Skipped); // the seven cancellation reasons (Chunk 67a) the tenant seed already installed
        Assert.Equal(6, results.Single(x => x.Step == "roles").Created);
        Assert.Equal(11, results.Single(x => x.Step == "emails").Created);
        Assert.Equal(12 + 5, results.Single(x => x.Step == "reasons").Created);
        Assert.Equal(4, results.Single(x => x.Step == "offers").Created);
        Assert.Equal(11, results.Single(x => x.Step == "fields").Created);
        Assert.Equal(3, results.Single(x => x.Step == "pipelines").Created);
        Assert.Equal(3, results.Single(x => x.Step == "automations").Created);
        Assert.Equal(3, results.Single(x => x.Step == "views").Created);
        Assert.Equal((0, 26), (results.Single(x => x.Step == "credentials").Created, results.Single(x => x.Step == "credentials").Skipped)); // the tenant seed already installed them

        using var context = Open();
        Assert.Equal(6, context.Role.Count(x => x.IsEditable));
        Assert.Equal(11, context.EmailTemplate.Count());
        Assert.Equal(4, context.OfferLetterTemplate.Count());
        Assert.Equal(5, context.OfferDeclineReason.Count());
        Assert.Equal(11, context.CustomField.Count());
        Assert.Equal(3, context.AutomationRule.Count());
        Assert.Equal(3, context.SavedView.Count());
        Assert.Equal("Keep me", context.Company.Single().Headline);
    }

    [Fact]
    public async Task Pipelines_AreCreatedWithTargetDaysAndTheChosenDefault()
    {
        var service = Service();

        await service.RunStep("pipelines", DefaultSelection());

        using var context = Open();
        var pipelines = context.Pipeline.Include(x => x.Stages).ToList();
        Assert.Equal(4, pipelines.Count);
        Assert.Equal("Physicians and advanced practice", Assert.Single(pipelines, x => x.IsDefault).Name);
        Assert.Contains(pipelines, x => x.Name == DefaultPipelineSeed.Name && !x.IsDefault);

        var locum = pipelines.Single(x => x.Name == "Locum tenens and per-diem");
        Assert.Equal("Withdrawn", locum.Stages.OrderBy(x => x.Ordinal).Last().Name);
        Assert.Equal(StageKindConstants.Withdrawn, locum.Stages.OrderBy(x => x.Ordinal).Last().Kind);
        Assert.All(locum.Stages.Where(x => x.Kind == StageKindConstants.Active), x => Assert.NotNull(x.TargetDays));
    }

    [Fact]
    public async Task Policies_UpdateOnlyTheSwitchesGivenAndKeepTheRestOfTheCompany()
    {
        var service = Service();

        var result = await service.RunStep("policies", new StarterSelectionModel
        {
            Policies = new Dictionary<string, bool> { ["slaAlertingEnabled"] = true, ["requireOpeningsForJobs"] = false },
        });

        Assert.Equal(1, result.Created);
        Assert.Equal(1, result.Skipped);
        using var context = Open();
        var company = context.Company.Single();
        Assert.True(company.SlaAlertingEnabled);
        Assert.False(company.RequireOpeningsForJobs);
        Assert.Equal("Acme Staffing", company.Name);
        Assert.Equal("Keep me", company.Headline);
    }

    [Fact]
    public async Task Rerunning_EveryStep_SkipsEverythingThatAlreadyExists()
    {
        var service = Service();
        var selection = DefaultSelection();
        await RunAll(service, selection);

        var second = await RunAll(service, selection);

        Assert.All(second, x => Assert.Equal(0, x.Created));
        Assert.All(second.Where(x => x.Step != "policies"), x => Assert.True(x.Skipped > 0, $"{x.Step} skipped nothing"));
        using var context = Open();
        Assert.Equal(11, context.EmailTemplate.Count());
        Assert.Equal(4, context.Pipeline.Count());
        Assert.Equal(3, context.SavedView.Count());
        Assert.Equal(3, context.AutomationRule.Count());
    }

    [Fact]
    public async Task Reasons_AddTheMissingCancellationReasonsByName_AfterTheOnesThere_AndLeaveARenamedOneAlone()
    {
        using (var context = Open())
        {
            context.AssignmentCancellationReason.RemoveRange(context.AssignmentCancellationReason.Where(x => x.Name != "Census low" && x.Name != "Did not show").ToList());
            context.AssignmentCancellationReason.Single(x => x.Name == "Did not show").Name = "No show"; // renamed: the default of the same name is added again, the tenant's own stays
            context.AssignmentCancellationReason.Single(x => x.Name == "Census low").SortOrder = 20;
            context.SaveChanges();
        }

        var result = await Service().RunStep("reasons", new StarterSelectionModel());

        using var after = Open();
        var reasons = after.AssignmentCancellationReason.OrderBy(x => x.SortOrder).ToList();
        Assert.Equal(8, reasons.Count);
        Assert.Contains(reasons, x => x.Name == "No show");
        Assert.Equal(1, after.AssignmentCancellationReason.Count(x => x.Name == "Census low"));
        Assert.Equal(1, after.AssignmentCancellationReason.Count(x => x.Name == "Did not show"));
        Assert.True(reasons.Where(x => x.Name is not ("Census low" or "No show")).All(x => x.SortOrder > 20)); // appended after the existing ones
        Assert.Equal(17 + 6, result.Created);
        Assert.Equal(1, result.Skipped); // only Census low was there by name
    }

    [Fact]
    public async Task Reasons_LinkRejectedReasonsToTheirEmailTemplatesAndAlwaysRun()
    {
        var service = Service();
        var selection = DefaultSelection();
        await service.RunStep("emails", selection);

        var result = await service.RunStep("reasons", new StarterSelectionModel());

        Assert.Equal(17, result.Created);
        using var context = Open();
        var rejected = context.OutcomeReason.Where(x => x.StageKind == StageKindConstants.Rejected).ToList();
        Assert.Equal(7, rejected.Count);
        Assert.All(rejected, x => Assert.NotNull(x.DefaultEmailTemplateId));
        Assert.All(context.OutcomeReason.Where(x => x.StageKind == StageKindConstants.Withdrawn), x => Assert.Null(x.DefaultEmailTemplateId));
    }

    [Fact]
    public async Task Views_UseTheAssessmentAndOfferStagesOfTheChosenPipelines()
    {
        var service = Service();
        var selection = DefaultSelection();
        await service.RunStep("pipelines", selection);

        var result = await service.RunStep("views", selection);

        Assert.Equal(3, result.Created);
        using var context = Open();
        var stages = context.PipelineStage.Include(x => x.Pipeline)
            .Where(x => x.Pipeline!.Name != DefaultPipelineSeed.Name).ToList();
        var offerIds = stages.Where(x => x.Kind == StageKindConstants.Active && x.Milestone == StageMilestoneConstants.Offer).Select(x => x.Id.ToString());
        var offersView = context.SavedView.Single(x => x.Name == "Offers in flight");
        Assert.Equal(SavedViewShareScopeConstants.Tenant, offersView.ShareScope);
        Assert.Equal(offerIds.Order(), offersView.FilterAst!.Value!.Split(',').Order());
    }

    [Fact]
    public async Task Automations_WithoutTheReceivedTemplate_SkipThatRuleAndSayWhy()
    {
        var service = Service();

        var result = await service.RunStep("automations", new StarterSelectionModel { GroupKeys = ["automations"] });

        Assert.Equal(2, result.Created);
        Assert.Equal(1, result.Skipped);
        Assert.Contains("e-mail template", result.Message);
        using var context = Open();
        Assert.DoesNotContain(context.AutomationRule, x => x.Name == StarterCatalog.ReceivedAutomationName);
    }

    [Fact]
    public async Task GroupNotSelected_DoesNothing()
    {
        var service = Service();

        var result = await service.RunStep("emails", new StarterSelectionModel { GroupKeys = ["fields"] });

        Assert.Equal(0, result.Created);
        using var context = Open();
        Assert.Empty(context.EmailTemplate);
    }

    [Fact]
    public async Task Roles_AreCreatedByKeyAndTheChosenOnesOnly()
    {
        var service = Service();

        var result = await service.RunStep("roles", new StarterSelectionModel { RoleKeys = ["compliance-officer", "COMPLIANCE-OFFICER", "executive"] });

        Assert.Equal(2, result.Created);
        using var context = Open();
        var compliance = context.Role.Single(x => x.Name == "Compliance Officer");
        Assert.True(compliance.IsEditable);
        Assert.Contains(PermissionConstants.ViewAuditLog, compliance.Permissions);
    }

    [Fact]
    public async Task Pipelines_WithNoneSelected_IsRejected()
    {
        var selection = DefaultSelection();
        selection.PipelineKeys = [];

        await Assert.ThrowsAsync<StarterSetupException>(() => Service().RunStep("pipelines", selection));
    }

    [Fact]
    public async Task Pipelines_WithADefaultOutsideTheList_IsRejectedAndCreatesNothing()
    {
        var selection = DefaultSelection();
        selection.DefaultPipelineKey = PipelineTemplateCatalog.MedicalOffice;

        await Assert.ThrowsAsync<StarterSetupException>(() => Service().RunStep("pipelines", selection));

        using var context = Open();
        Assert.Equal(1, context.Pipeline.Count());
    }

    [Fact]
    public async Task Pipelines_WhenTheChosenDefaultAlreadyExistedButWasNotDefault_MakesItTheDefault()
    {
        var service = Service();
        await GetService<PipelineService>().CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = PipelineTemplateCatalog.MedicalPhysician });

        var result = await service.RunStep("pipelines", DefaultSelection());

        Assert.Equal(2, result.Created);
        Assert.Equal(1, result.Skipped);
        using var context = Open();
        Assert.Equal("Physicians and advanced practice", Assert.Single(context.Pipeline, x => x.IsDefault).Name);
    }

    [Theory]
    [InlineData("nope")]
    [InlineData("")]
    public async Task UnknownStep_IsRejected(string step)
    {
        await Assert.ThrowsAsync<StarterSetupException>(() => Service().RunStep(step, DefaultSelection()));
    }

    [Fact]
    public async Task UnknownRolePolicyPipelineOrGroupKey_IsRejected()
    {
        var service = Service();

        await Assert.ThrowsAsync<StarterSetupException>(() => service.RunStep("roles", new StarterSelectionModel { RoleKeys = ["nope"] }));
        await Assert.ThrowsAsync<StarterSetupException>(() => service.RunStep("policies", new StarterSelectionModel { Policies = new() { ["nope"] = true } }));
        await Assert.ThrowsAsync<StarterSetupException>(() => service.RunStep("pipelines", new StarterSelectionModel { PipelineKeys = ["nope"], DefaultPipelineKey = "nope" }));
        await Assert.ThrowsAsync<StarterSetupException>(() => service.RunStep("emails", new StarterSelectionModel { GroupKeys = ["nope"] }));
    }

    [Fact]
    public async Task Credentials_AddsTheTwoRoleTypesToAnOlderTenant_WithTheirRoles()
    {
        var service = Service();
        using (var context = Open())
        {
            context.CredentialType.RemoveRange(context.CredentialType.Where(x => x.Role != null));
            context.SaveChanges();
        }

        var result = await service.RunStep(StarterCatalog.CredentialsStep, DefaultSelection());

        Assert.Equal((2, 24), (result.Created, result.Skipped));
        using var after = Open();
        Assert.Equal(CredentialTypeRoleConstants.Competency, after.CredentialType.Single(x => x.Name == "Skills checklist / competency").Role);
        Assert.Equal(CredentialTypeRoleConstants.BackgroundCheck, after.CredentialType.Single(x => x.Name == "Background check").Role);
    }

    [Fact]
    public async Task Credentials_DoesNotAddASecondBackgroundCheck_WhenARenamedTypeAlreadyHoldsTheRole()
    {
        var service = Service();
        using (var context = Open())
        {
            context.CredentialType.Single(x => x.Name == "Background check").Name = "Our background screen";
            context.CredentialType.RemoveRange(context.CredentialType.Where(x => x.Role == CredentialTypeRoleConstants.Competency));
            context.SaveChanges();
        }

        var result = await service.RunStep(StarterCatalog.CredentialsStep, DefaultSelection());

        Assert.Equal((1, 25), (result.Created, result.Skipped));
        using var after = Open();
        Assert.DoesNotContain(after.CredentialType, x => x.Name == "Background check");
        Assert.Equal(1, after.CredentialType.Count(x => x.Role == CredentialTypeRoleConstants.BackgroundCheck));
        Assert.Equal(1, after.CredentialType.Count(x => x.Role == CredentialTypeRoleConstants.Competency));
    }
}
