using System.ComponentModel.DataAnnotations;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Services;
using Nullref.HireHub.Services.Core.Features.CustomField.Models;
using Nullref.HireHub.Services.Core.Features.CustomField.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.CustomField.Services;

/// <summary>CustomField.GhostText: a real nullable column, trimmed on save, blank stored as null,
/// max 200 characters, round-tripped through List and the job-question projection.</summary>
public class CustomFieldServiceTests : TestBase
{
    private CustomFieldService GetCustomFieldService() => GetService<CustomFieldService>();

    private static CreateCustomFieldModel NewModel(string? ghostText) => new()
    {
        Name = $"Field-{Guid.NewGuid():N}",
        Type = CustomFieldTypeConstants.Text,
        GhostText = ghostText,
    };

    [Fact]
    public async Task Create_PersistsTrimmedGhostText_AndListReturnsIt()
    {
        var service = GetCustomFieldService();

        var created = await service.Create(NewModel("  e.g. 2 weeks  "));

        Assert.Equal("e.g. 2 weeks", created.GhostText);
        using var context = OpenTenantContext();
        Assert.Equal("e.g. 2 weeks", context.CustomField.Single(x => x.Id == created.Id).GhostText);
        Assert.Equal("e.g. 2 weeks", (await service.List()).Items.Single(x => x.Id == created.Id).GhostText);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_StoresBlankGhostTextAsNull(string? ghostText)
    {
        var created = await GetCustomFieldService().Create(NewModel(ghostText));

        Assert.Null(created.GhostText);
    }

    [Fact]
    public async Task Update_ChangesAndClearsGhostText()
    {
        var service = GetCustomFieldService();
        var created = await service.Create(NewModel("first"));

        var updated = await service.Update(created.Id, new UpdateCustomFieldModel { Name = "Renamed", GhostText = " second " });
        Assert.Equal("second", updated.GhostText);

        var cleared = await service.Update(created.Id, new UpdateCustomFieldModel { Name = "Renamed", GhostText = "" });
        Assert.Null(cleared.GhostText);
    }

    [Fact]
    public void Validate_RejectsGhostTextOverMaxLength()
    {
        var max = TenantEntity.CustomField.MaxLengthValues.GhostText;
        var tooLong = NewModel(new string('x', max + 1));
        var ok = NewModel(new string('x', max));

        var errors = tooLong.Validate(new ValidationContext(tooLong)).ToList();

        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(CreateCustomFieldModel.GhostText)));
        Assert.DoesNotContain(ok.Validate(new ValidationContext(ok)), e => e.MemberNames.Contains(nameof(CreateCustomFieldModel.GhostText)));
    }

    [Fact]
    public async Task JobQuestionList_ExposesTheCustomFieldsGhostText()
    {
        var field = await GetCustomFieldService().Create(NewModel("Tell us more"));
        Guid jobId;
        using (var context = OpenTenantContext())
        {
            var job = new TenantEntity.Job { Title = "Engineer", PipelineId = context.Pipeline.Single(x => x.IsDefault).Id };
            context.Job.Add(job);
            context.SaveChanges();
            jobId = job.Id;
        }
        var questions = GetService<JobQuestionService>();

        var added = await questions.Add(jobId, new AddJobQuestionModel { CustomFieldId = field.Id });

        Assert.Equal("Tell us more", added.GhostText);
        Assert.Equal("Tell us more", (await questions.List(jobId)).Items.Single().GhostText);
    }
}
