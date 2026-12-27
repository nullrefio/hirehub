using Nullref.HireHub.Services.Core.Features.Scorecard.Models;
using Nullref.HireHub.Services.Core.Features.Scorecard.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Scorecard.Services;

/// <summary>TIER0-CHUNK11-SPEC.md §0 Decisions 1/4 — one Scorecard per Job, and the
/// 4-category/6-attribute-per-category caps.</summary>
public class ScorecardServiceTests : TestBase
{
    private Guid SeedJob()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    private ScorecardService BuildService() => GetService<ScorecardService>();

    [Fact]
    public async Task Create_SucceedsForAJobWithNoScorecardYet()
    {
        var jobId = SeedJob();
        var service = BuildService();

        var scorecard = await service.Create(jobId, new SaveScorecardModel { Name = "Engineering Scorecard" });

        Assert.Equal(jobId, scorecard.JobId);
        Assert.Equal("Engineering Scorecard", scorecard.Name);
    }

    [Fact]
    public async Task Create_RejectsASecondScorecardForTheSameJob()
    {
        var jobId = SeedJob();
        var service = BuildService();

        await service.Create(jobId, new SaveScorecardModel { Name = "First" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Create(jobId, new SaveScorecardModel { Name = "Second" }));
    }

    [Fact]
    public async Task Update_ChangesName()
    {
        var jobId = SeedJob();
        var service = BuildService();
        await service.Create(jobId, new SaveScorecardModel { Name = "Original" });

        var updated = await service.Update(jobId, new SaveScorecardModel { Name = "Renamed" });

        Assert.Equal("Renamed", updated.Name);
    }

    [Fact]
    public async Task AddCategory_AllowsUpToFourCategories_RejectsAFifth()
    {
        var jobId = SeedJob();
        var service = BuildService();
        var scorecard = await service.Create(jobId, new SaveScorecardModel { Name = "Scorecard" });

        for (var i = 0; i < ScorecardService.MaxCategories; i++)
            await service.AddCategory(scorecard.Id, new SaveScorecardCategoryModel { Name = $"Category {i}", DisplayOrder = i });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.AddCategory(scorecard.Id, new SaveScorecardCategoryModel { Name = "Category 5", DisplayOrder = ScorecardService.MaxCategories }));
    }

    [Fact]
    public async Task AddAttribute_AllowsUpToSixAttributes_RejectsASeventh()
    {
        var jobId = SeedJob();
        var service = BuildService();
        var scorecard = await service.Create(jobId, new SaveScorecardModel { Name = "Scorecard" });
        var category = await service.AddCategory(scorecard.Id, new SaveScorecardCategoryModel { Name = "Category", DisplayOrder = 0 });

        for (var i = 0; i < ScorecardService.MaxAttributesPerCategory; i++)
            await service.AddAttribute(category.Id, new SaveScorecardAttributeModel { Name = $"Attribute {i}", DisplayOrder = i });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.AddAttribute(category.Id, new SaveScorecardAttributeModel { Name = "Attribute 7", DisplayOrder = ScorecardService.MaxAttributesPerCategory }));
    }

    [Fact]
    public async Task UpdateAttribute_ChangesNameAndDisplayOrder()
    {
        var jobId = SeedJob();
        var service = BuildService();
        var scorecard = await service.Create(jobId, new SaveScorecardModel { Name = "Scorecard" });
        var category = await service.AddCategory(scorecard.Id, new SaveScorecardCategoryModel { Name = "Category", DisplayOrder = 0 });
        var attribute = await service.AddAttribute(category.Id, new SaveScorecardAttributeModel { Name = "Attribute", DisplayOrder = 0 });

        var updated = await service.UpdateAttribute(attribute.Id, new SaveScorecardAttributeModel { Name = "Renamed", DisplayOrder = 1 });

        Assert.Equal("Renamed", updated.Name);
        Assert.Equal(1, updated.DisplayOrder);
    }

    [Fact]
    public async Task DeleteAttribute_SucceedsWhenNotReferencedByAnyRating()
    {
        var jobId = SeedJob();
        var service = BuildService();
        var scorecard = await service.Create(jobId, new SaveScorecardModel { Name = "Scorecard" });
        var category = await service.AddCategory(scorecard.Id, new SaveScorecardCategoryModel { Name = "Category", DisplayOrder = 0 });
        var attribute = await service.AddAttribute(category.Id, new SaveScorecardAttributeModel { Name = "Attribute", DisplayOrder = 0 });

        await service.DeleteAttribute(attribute.Id);

        using var context = OpenTenantContext();
        Assert.Empty(context.ScorecardAttribute);
    }

    [Fact]
    public async Task DeleteAttribute_RejectsWhenReferencedByARealSubmissionRating()
    {
        var jobId = SeedJob();
        var service = BuildService();
        var scorecard = await service.Create(jobId, new SaveScorecardModel { Name = "Scorecard" });
        var category = await service.AddCategory(scorecard.Id, new SaveScorecardCategoryModel { Name = "Category", DisplayOrder = 0 });
        var attribute = await service.AddAttribute(category.Id, new SaveScorecardAttributeModel { Name = "Attribute", DisplayOrder = 0 });

        using (var context = OpenTenantContext())
        {
            var submission = new TenantEntity.ScorecardSubmission { InterviewKitId = Guid.NewGuid(), InterviewerUserId = Guid.NewGuid() };
            context.ScorecardSubmission.Add(submission);
            context.ScorecardSubmissionRating.Add(new TenantEntity.ScorecardSubmissionRating
            {
                ScorecardSubmissionId = submission.Id,
                ScorecardAttributeId = attribute.Id,
                Rating = ScorecardRatingConstants.Yes,
            });
            context.SaveChanges();
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteAttribute(attribute.Id));

        using (var verifyContext = OpenTenantContext())
            Assert.Single(verifyContext.ScorecardAttribute);
    }

    [Fact]
    public async Task DeleteCategory_RejectsWhenAnAttributeUnderItHasARealSubmissionRating()
    {
        var jobId = SeedJob();
        var service = BuildService();
        var scorecard = await service.Create(jobId, new SaveScorecardModel { Name = "Scorecard" });
        var category = await service.AddCategory(scorecard.Id, new SaveScorecardCategoryModel { Name = "Category", DisplayOrder = 0 });
        var attribute = await service.AddAttribute(category.Id, new SaveScorecardAttributeModel { Name = "Attribute", DisplayOrder = 0 });

        using (var context = OpenTenantContext())
        {
            var submission = new TenantEntity.ScorecardSubmission { InterviewKitId = Guid.NewGuid(), InterviewerUserId = Guid.NewGuid() };
            context.ScorecardSubmission.Add(submission);
            context.ScorecardSubmissionRating.Add(new TenantEntity.ScorecardSubmissionRating
            {
                ScorecardSubmissionId = submission.Id,
                ScorecardAttributeId = attribute.Id,
                Rating = ScorecardRatingConstants.Yes,
            });
            context.SaveChanges();
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteCategory(category.Id));
    }

    [Fact]
    public async Task DeleteCategory_SucceedsAndRemovesItsAttributesWhenNoRatingsExist()
    {
        var jobId = SeedJob();
        var service = BuildService();
        var scorecard = await service.Create(jobId, new SaveScorecardModel { Name = "Scorecard" });
        var category = await service.AddCategory(scorecard.Id, new SaveScorecardCategoryModel { Name = "Category", DisplayOrder = 0 });
        await service.AddAttribute(category.Id, new SaveScorecardAttributeModel { Name = "Attribute", DisplayOrder = 0 });

        await service.DeleteCategory(category.Id);

        using var context = OpenTenantContext();
        Assert.Empty(context.ScorecardCategory);
        Assert.Empty(context.ScorecardAttribute);
    }
}
