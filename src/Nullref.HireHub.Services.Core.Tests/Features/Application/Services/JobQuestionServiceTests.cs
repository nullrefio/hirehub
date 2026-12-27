using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Application.Services;

/// <summary>TIER0-CHUNK7-SPEC.md §0 Decision 1/2, §6: JobCustomField CRUD, the 25-question cap,
/// idempotent duplicate-add, and Reorder's two-pass negative-offset technique (copied from
/// PipelineService.ReorderStages).</summary>
public class JobQuestionServiceTests : TestBase
{
    private JobQuestionService GetJobQuestionService() => GetService<JobQuestionService>();

    private TenantEntity.Job CreateJob()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var job = new TenantEntity.Job { Title = "Engineer", PipelineId = pipelineId };
        context.Job.Add(job);
        context.SaveChanges();
        return job;
    }

    private TenantEntity.CustomField CreateCustomField(bool isRequired = false, string name = "Field")
    {
        using var context = OpenTenantContext();
        var field = new TenantEntity.CustomField
        {
            Name = $"{name}-{Guid.NewGuid():N}",
            Type = CustomFieldTypeConstants.Text,
            IsRequired = isRequired,
        };
        context.CustomField.Add(field);
        context.SaveChanges();
        return field;
    }

    [Fact]
    public async Task Add_CreatesAJobCustomField_WithNextDisplayOrder()
    {
        var job = CreateJob();
        var field1 = CreateCustomField();
        var field2 = CreateCustomField();
        var service = GetJobQuestionService();

        var q1 = await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = field1.Id });
        var q2 = await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = field2.Id });

        Assert.Equal(0, q1.DisplayOrder);
        Assert.Equal(1, q2.DisplayOrder);
    }

    [Fact]
    public async Task Add_IsIdempotent_OnADuplicateCustomField()
    {
        var job = CreateJob();
        var field = CreateCustomField();
        var service = GetJobQuestionService();

        var first = await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = field.Id });
        var second = await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = field.Id });

        Assert.Equal(first.Id, second.Id);
        Assert.Single((await service.List(job.Id)).Items);
    }

    [Fact]
    public async Task Add_ComputesEffectiveIsRequired_FromOverrideOrCustomField()
    {
        var job = CreateJob();
        var optionalField = CreateCustomField(isRequired: false);
        var requiredField = CreateCustomField(isRequired: true);
        var service = GetJobQuestionService();

        var inherited = await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = optionalField.Id });
        var overridden = await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = optionalField.Id, IsRequiredOverride = true });
        var inheritedRequired = await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = requiredField.Id });

        // The second Add on optionalField is a duplicate (JobId, CustomFieldId) so it's
        // idempotent and returns the FIRST row unchanged, not applying the override — confirm
        // that, then test the override via a distinct field.
        Assert.False(inherited.IsRequired);
        Assert.Equal(inherited.Id, overridden.Id);
        Assert.False(overridden.IsRequired);
        Assert.True(inheritedRequired.IsRequired);
    }

    [Fact]
    public async Task Add_AppliesOverride_OnAFreshQuestion()
    {
        var job = CreateJob();
        var optionalField = CreateCustomField(isRequired: false);
        var service = GetJobQuestionService();

        var overridden = await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = optionalField.Id, IsRequiredOverride = true });

        Assert.True(overridden.IsRequired);
    }

    [Fact]
    public async Task Add_Rejects_ANewQuestionPastTheTwentyFifth()
    {
        var job = CreateJob();
        var service = GetJobQuestionService();

        for (var i = 0; i < JobQuestionService.MaxQuestionsPerJob; i++)
        {
            await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = CreateCustomField(name: $"F{i}").Id });
        }

        Assert.Equal(JobQuestionService.MaxQuestionsPerJob, ((await service.List(job.Id)).Items).Count);

        var overflow = CreateCustomField(name: "Overflow");
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = overflow.Id }));
    }

    [Fact]
    public async Task Remove_DeletesTheQuestion()
    {
        var job = CreateJob();
        var field = CreateCustomField();
        var service = GetJobQuestionService();
        var added = await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = field.Id });

        await service.Remove(job.Id, new RemoveJobQuestionModel { JobCustomFieldId = added.Id });

        Assert.Empty((await service.List(job.Id)).Items);
    }

    [Fact]
    public async Task Remove_ThrowsNotFound_ForAQuestionOnAnotherJob()
    {
        var job = CreateJob();
        var otherJob = CreateJob();
        var field = CreateCustomField();
        var service = GetJobQuestionService();
        var added = await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = field.Id });

        await Assert.ThrowsAnyAsync<Exception>(() => service.Remove(otherJob.Id, new RemoveJobQuestionModel { JobCustomFieldId = added.Id }));
    }

    [Fact]
    public async Task Reorder_RewritesDisplayOrder_WithNoTransientUniqueIndexCollision()
    {
        var job = CreateJob();
        var service = GetJobQuestionService();

        var q1 = await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = CreateCustomField(name: "A").Id });
        var q2 = await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = CreateCustomField(name: "B").Id });
        var q3 = await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = CreateCustomField(name: "C").Id });

        // Reverse the order — this would collide transiently under a naive direct-write since
        // (JobId, DisplayOrder) is uniquely indexed.
        await service.Reorder(job.Id, new ReorderJobQuestionModel { OrderedJobCustomFieldIds = [q3.Id, q2.Id, q1.Id] });

        var reordered = (await service.List(job.Id)).Items;
        Assert.Equal([q3.Id, q2.Id, q1.Id], reordered.Select(x => x.Id));
        Assert.Equal([0, 1, 2], reordered.Select(x => x.DisplayOrder));
    }

    [Fact]
    public async Task Reorder_Rejects_AnIncompleteList()
    {
        var job = CreateJob();
        var service = GetJobQuestionService();
        var q1 = await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = CreateCustomField(name: "A").Id });
        await service.Add(job.Id, new AddJobQuestionModel { CustomFieldId = CreateCustomField(name: "B").Id });

        await Assert.ThrowsAsync<ArgumentException>(() => service.Reorder(job.Id, new ReorderJobQuestionModel { OrderedJobCustomFieldIds = [q1.Id] }));
    }
}
