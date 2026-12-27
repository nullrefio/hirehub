using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.Integration.Services;
using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Job.Services;
using Nullref.HireHub.Services.Core.Features.Pipeline.Models;
using Nullref.HireHub.Services.Core.Features.Pipeline.Services;
using Nullref.HireHub.Services.Core.Features.Setup.Models;
using Nullref.HireHub.Services.Core.Features.Setup.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Setup.Services;

/// <summary>Chunk 48: the setup status is computed from existing data, one flag at a time.</summary>
public class SetupServiceTests : TestBase
{
    private const string Slug = "acme";

    private SetupService Service(bool withBaseUrl = true)
    {
        using (var admin = OpenAdminContext())
        {
            if (!admin.Tenant.Any(x => x.Id == TenantId))
            {
                admin.Tenant.Add(new AdminEntity.Tenant(TenantId) { Name = "Acme", Slug = Slug, IsCreated = true });
                admin.SaveChanges();
            }
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(withBaseUrl ? new Dictionary<string, string?> { ["PublicSiteBaseUrl"] = "https://hire.test/" } : [])
            .Build();
        var links = GetService<IntegrationCareerSiteLinks>(OpenAdminContext(), configuration);
        return GetService<SetupService>(links);
    }

    private void Company(Action<TenantEntity.Company> change)
    {
        using var context = TenantDataContextType.Create(TenantOptions, TenantId);
        var company = context.Company.FirstOrDefault();
        if (company == null)
        {
            company = new TenantEntity.Company { Name = "Acme" };
            context.Company.Add(company);
        }

        change(company);
        context.SaveChanges();
    }

    private void Users(int active, int inactive = 0)
    {
        using var context = TenantDataContextType.Create(TenantOptions, TenantId);
        for (var i = 0; i < active + inactive; i++)
        {
            context.UserAccount.Add(new TenantEntity.UserAccount
            {
                Email = $"user{i}@acme.test",
                FirstName = "U",
                LastName = i.ToString(),
                IsActive = i < active,
            });
        }

        context.SaveChanges();
    }

    [Fact]
    public async Task FreshTenant_NothingIsDone()
    {
        var status = await Service().GetStatus();

        Assert.False(status.CompanyProfileDone);
        Assert.False(status.PipelineReady);
        Assert.False(status.FirstJobCreated);
        Assert.False(status.FirstJobPosted);
        Assert.False(status.TeammateAdded);
        Assert.Equal("https://hire.test/careers/acme", status.CareerSiteUrl);
    }

    [Fact]
    public async Task CareerSiteUrl_IsNullWithoutAPublicSiteBaseUrl()
        => Assert.Null((await Service(withBaseUrl: false).GetStatus()).CareerSiteUrl);

    [Fact]
    public async Task CompanyProfile_NeedsALogoOrAHeadline()
    {
        Company(x => x.PrimaryColorHex = "#336699");
        Assert.False((await Service().GetStatus()).CompanyProfileDone);

        Company(x => x.Headline = "   ");
        Assert.False((await Service().GetStatus()).CompanyProfileDone);

        Company(x => x.Headline = "Join us");
        Assert.True((await Service().GetStatus()).CompanyProfileDone);
    }

    [Fact]
    public async Task CompanyProfile_ALogoAloneIsEnough()
    {
        Company(x => x.LogoUrl = "https://acme.test/logo.png");

        Assert.True((await Service().GetStatus()).CompanyProfileDone);
    }

    [Fact]
    public async Task Pipeline_AnotherPipelineMakesItReady()
    {
        await GetService<PipelineService>().Create(new CreatePipelineModel { Name = "Second" });

        Assert.True((await Service().GetStatus()).PipelineReady);
    }

    [Fact]
    public async Task Pipeline_ATemplatePipelineMadeDefaultMakesItReady()
    {
        await GetService<PipelineService>().CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "hourly", MakeDefault = true });

        Assert.True((await Service().GetStatus()).PipelineReady);
    }

    [Fact]
    public async Task Pipeline_RenamingTheDefaultPipelineMakesItReady()
    {
        var pipelines = GetService<PipelineService>();
        var pipeline = await pipelines.GetDefault();
        await pipelines.Update(pipeline.Id, new UpdatePipelineModel { Name = "Ours", Description = pipeline.Description, IsActive = true });

        Assert.True((await Service().GetStatus()).PipelineReady);
    }

    [Fact]
    public async Task Pipeline_EditingAStageOfTheDefaultPipelineMakesItReady()
    {
        var pipelines = GetService<PipelineService>();
        var stage = (await pipelines.GetDefault()).Stages[1];
        await pipelines.UpdateStage(stage.Id, new UpdatePipelineStageModel
        {
            Name = "Phone screen",
            CandidateFacingName = stage.CandidateFacingName,
            Kind = stage.Kind,
            Milestone = stage.Milestone,
            IsSelectionProcedure = stage.IsSelectionProcedure,
        });

        Assert.True((await Service().GetStatus()).PipelineReady);
    }

    [Fact]
    public async Task Pipeline_SettingATargetDaysOnADefaultStageMakesItReady()
    {
        var pipelines = GetService<PipelineService>();
        var stage = (await pipelines.GetDefault()).Stages[0];
        await pipelines.UpdateStage(stage.Id, new UpdatePipelineStageModel
        {
            Name = stage.Name,
            CandidateFacingName = stage.CandidateFacingName,
            Kind = stage.Kind,
            Milestone = stage.Milestone,
            IsSelectionProcedure = stage.IsSelectionProcedure,
            TargetDays = 3,
        });

        Assert.True((await Service().GetStatus()).PipelineReady);
    }

    [Fact]
    public async Task Pipeline_AddingAStageToTheDefaultPipelineMakesItReady()
    {
        var pipelines = GetService<PipelineService>();
        var pipeline = await pipelines.GetDefault();
        await pipelines.AddStage(pipeline.Id, new CreatePipelineStageModel { Name = "Trial", Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Assessment });

        Assert.True((await Service().GetStatus()).PipelineReady);
    }

    [Fact]
    public async Task Pipeline_ReorderingTheDefaultStagesMakesItReady()
    {
        var pipelines = GetService<PipelineService>();
        var pipeline = await pipelines.GetDefault();
        var ids = pipeline.Stages.Select(x => x.Id).ToList();
        (ids[1], ids[2]) = (ids[2], ids[1]);
        await pipelines.ReorderStages(pipeline.Id, new ReorderPipelineStagesModel { OrderedStageIds = ids });

        Assert.True((await Service().GetStatus()).PipelineReady);
    }

    [Fact]
    public async Task Jobs_CreatedThenPosted()
    {
        var jobs = GetService<JobService>(GetJobAuthorizationService());
        var job = await jobs.Create(new CreateJobModel { Title = "Nurse" });

        var created = await Service().GetStatus();
        Assert.True(created.FirstJobCreated);
        Assert.False(created.FirstJobPosted);

        await jobs.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });
        await jobs.RecordEvent(job.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted });

        var posted = await Service().GetStatus();
        Assert.True(posted.FirstJobCreated);
        Assert.True(posted.FirstJobPosted);
    }

    [Fact]
    public async Task Teammate_NeedsMoreThanOneActiveUser()
    {
        Users(active: 1, inactive: 2);
        Assert.False((await Service().GetStatus()).TeammateAdded);

        Users(active: 1);
        Assert.True((await Service().GetStatus()).TeammateAdded);
    }
}
