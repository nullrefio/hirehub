using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Job.Services;
using Nullref.HireHub.Services.Core.Features.Job.Utilities;
using Nullref.HireHub.Services.Core.Features.Pipeline.Models;
using Nullref.HireHub.Services.Core.Features.Pipeline.Services;
using Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Pipeline.Services;

/// <summary>Chunk 48: starter pipeline templates and sample jobs.</summary>
public class PipelineTemplateTests : TestBase
{
    private PipelineService Service() => GetService<PipelineService>();

    [Fact]
    public async Task ListTemplates_ReturnsTheFourGeneralAndTheSixMedicalStarterTemplates()
    {
        var result = await Service().ListTemplates();

        Assert.Equal(
            ["general", "healthcare", "hourly", "engineering", "medical-physician", "medical-locum", "medical-nursing", "medical-behavioral", "medical-allied", "medical-office"],
            result.Items.Select(x => x.Key));
        Assert.Equal(["general", "general", "general", "general"], result.Items.Take(4).Select(x => x.Sector));
        Assert.All(result.Items.Skip(4), x => Assert.Equal("medical", x.Sector));
        Assert.Equal(["medical-physician", "medical-locum", "medical-nursing"], result.Items.Where(x => x.Preselected).Select(x => x.Key));
    }

    [Fact]
    public async Task CreateFromTemplate_CopiesTargetDaysAndTheWithdrawnStage()
    {
        var result = await Service().CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "medical-nursing" });

        Assert.Equal(
            ["Applied", "Recruiter screen", "License and certification check", "Submitted to client", "Clinical interview", "Skills and references", "Offer", "Hired", "Rejected", "Withdrawn"],
            result.Stages.Select(x => x.Name));
        Assert.Equal([2, 3, 5, 2, 5, 5, 4, null, null, null], result.Stages.Select(x => x.TargetDays));
        var withdrawn = result.Stages[^1];
        Assert.Equal(StageKindConstants.Withdrawn, withdrawn.Kind);
        Assert.Equal(StageMilestoneConstants.Archived, withdrawn.Milestone);
    }

    [Theory]
    [InlineData("general", new[] { "Applied", "Screen", "Interview", "Final interview", "Offer", "Hired", "Rejected" })]
    [InlineData("healthcare", new[] { "Applied", "Screen", "Credential check", "Submitted to client", "Interview", "Reference check", "Offer", "Hired", "Rejected" })]
    [InlineData("hourly", new[] { "Applied", "Phone screen", "Meet in person", "Trial shift", "Offer", "Hired", "Rejected" })]
    [InlineData("engineering", new[] { "Applied", "Recruiter screen", "Technical interview", "Onsite / panel", "Offer", "Hired", "Rejected" })]
    public async Task CreateFromTemplate_BuildsTheStagesInOrderWithHiredAndRejectedKinds(string key, string[] stageNames)
    {
        var result = await Service().CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = key });

        Assert.Equal(stageNames, result.Stages.Select(x => x.Name));
        Assert.Equal(Enumerable.Range(0, stageNames.Length), result.Stages.Select(x => x.Ordinal));
        Assert.All(result.Stages, x => Assert.Equal(x.Name, x.CandidateFacingName));

        var hired = Assert.Single(result.Stages, x => x.Kind == StageKindConstants.Hired);
        Assert.Equal("Hired", hired.Name);
        Assert.Equal(StageMilestoneConstants.Hired, hired.Milestone);
        var rejected = Assert.Single(result.Stages, x => x.Kind == StageKindConstants.Rejected);
        Assert.Equal("Rejected", rejected.Name);
        Assert.Equal(StageMilestoneConstants.Archived, rejected.Milestone);
        Assert.Equal(stageNames.Length - 2, result.Stages.Count(x => x.Kind == StageKindConstants.Active));
        Assert.Equal(StageKindConstants.Active, result.Stages[0].Kind);
        Assert.False(result.Stages[0].IsSelectionProcedure);
    }

    [Fact]
    public async Task CreateFromTemplate_UsesTheTemplateNameWhenNoneIsGivenAndIsNotTheDefault()
    {
        var result = await Service().CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "hourly", Name = "  " });

        Assert.Equal("Hourly / local business", result.Name);
        Assert.False(result.IsDefault);
        Assert.True(result.IsActive);
        Assert.Equal(1, (await Service().List()).Items.Count(x => x.IsDefault));
    }

    [Fact]
    public async Task CreateFromTemplate_UsesTheGivenNameAndAcceptsAnyKeyCase()
    {
        var result = await Service().CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "Engineering", Name = " Platform hiring " });

        Assert.Equal("Platform hiring", result.Name);
    }

    [Fact]
    public async Task CreateFromTemplate_MakeDefault_MovesTheDefaultFlagToTheNewPipeline()
    {
        var service = Service();
        var previous = await service.GetDefault();

        var created = await service.CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "healthcare", MakeDefault = true });

        Assert.True(created.IsDefault);
        var all = (await service.List()).Items;
        Assert.Equal(created.Id, Assert.Single(all, x => x.IsDefault).Id);
        Assert.False(all.Single(x => x.Id == previous.Id).IsDefault);
        Assert.Equal(created.Id, (await service.GetDefault()).Id);
    }

    [Fact]
    public async Task CreateFromTemplate_UnknownKey_IsAValidationError()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            Service().CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "nope" }));

        Assert.Single((await Service().List()).Items);
    }

    [Fact]
    public async Task CreateFromTemplate_NameTooLong_IsAValidationError()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            Service().CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "general", Name = new string('x', 151) }));
    }

    [Fact]
    public void Catalog_EveryTemplateHasOneHiredAndOneRejectedStageAndUniqueStageNames()
    {
        foreach (var template in PipelineTemplateCatalog.All)
        {
            Assert.Single(template.Stages, x => x.Kind == StageKindConstants.Hired);
            Assert.Single(template.Stages, x => x.Kind == StageKindConstants.Rejected);
            Assert.Equal(template.Stages.Count, template.Stages.Select(x => x.Name).Distinct().Count());
            // Hired then Rejected, optionally followed by one Withdrawn stage (the starter wizard's medical templates).
            var closing = template.Stages.Where(x => x.Kind != StageKindConstants.Active).Select(x => x.Kind).ToList();
            Assert.True(closing.SequenceEqual([StageKindConstants.Hired, StageKindConstants.Rejected])
                || closing.SequenceEqual([StageKindConstants.Hired, StageKindConstants.Rejected, StageKindConstants.Withdrawn]));
            Assert.Equal(closing.Count, template.Stages.Count - template.Stages.Count(x => x.Kind == StageKindConstants.Active));
            Assert.All(template.Stages.TakeLast(closing.Count), x => Assert.NotEqual(StageKindConstants.Active, x.Kind));
        }
    }

    [Fact]
    public async Task JobListTemplates_HasTwoOrThreeSamplesForEveryPipelineTemplate()
    {
        var samples = (await GetService<JobService>(GetJobAuthorizationService()).ListTemplates()).Items;

        foreach (var template in PipelineTemplateCatalog.All)
        {
            var count = samples.Count(x => x.PipelineTemplateKey == template.Key);
            Assert.InRange(count, 2, 3);
        }

        Assert.Equal(samples.Count, samples.Select(x => x.Key).Distinct().Count());
        Assert.All(samples, x =>
        {
            Assert.False(string.IsNullOrWhiteSpace(x.Title));
            Assert.False(string.IsNullOrWhiteSpace(x.Summary));
            Assert.False(string.IsNullOrWhiteSpace(x.Description));
            Assert.False(string.IsNullOrWhiteSpace(x.EmploymentType));
            Assert.DoesNotContain('\r', x.Description);
            Assert.NotNull(JobTemplateCatalog.Find(x.Key));
        });
    }
}
