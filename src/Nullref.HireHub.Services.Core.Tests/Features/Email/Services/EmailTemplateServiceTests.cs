using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Email.Services;

/// <summary>TIER0-CHUNK9-SPEC.md §0 Decision 4/5 — EmailTemplate CRUD and the fixed token
/// allow-list save-time validation.</summary>
public class EmailTemplateServiceTests : TestBase
{
    [Fact]
    public async Task Create_SucceedsWithOnlyAllowedTokens()
    {
        var service = GetService<EmailTemplateService>();

        var model = await service.Create(new SaveEmailTemplateModel
        {
            Name = "Rejection - generic",
            Subject = "Update on your application to {{job.title}}",
            Body = "Dear {{candidate.first_name}} {{candidate.last_name}}, thanks for applying to {{company.name}}.",
        });

        Assert.NotEqual(Guid.Empty, model.Id);
        var fetched = await service.Get(model.Id);
        Assert.Equal(model.Subject, fetched.Subject);
    }

    [Fact]
    public async Task Create_RejectsAnUnknownToken_NamingIt()
    {
        var service = GetService<EmailTemplateService>();

        var ex = await Assert.ThrowsAsync<RequestValidationException>(() => service.Create(new SaveEmailTemplateModel
        {
            Name = "Bad template",
            Subject = "Hello {{candidate.frist_name}}",
            Body = "Body",
        }));

        var allMessages = string.Join(" ", ex.Errors.SelectMany(x => x.Value).Select(x => x.Message));
        Assert.Contains("frist_name", allMessages);
    }

    [Fact]
    public async Task Create_RejectsADuplicateName()
    {
        var service = GetService<EmailTemplateService>();
        await service.Create(new SaveEmailTemplateModel { Name = "Welcome", Subject = "s", Body = "b" });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.Create(new SaveEmailTemplateModel { Name = "Welcome", Subject = "s2", Body = "b2" }));
    }

    [Fact]
    public async Task Update_RejectsAnUnknownToken()
    {
        var service = GetService<EmailTemplateService>();
        var model = await service.Create(new SaveEmailTemplateModel { Name = "T", Subject = "s", Body = "b" });

        await Assert.ThrowsAnyAsync<Exception>(() => service.Update(model.Id, new SaveEmailTemplateModel
        {
            Name = "T",
            Subject = "s",
            Body = "{{nonsense.token}}",
        }));
    }

    [Fact]
    public async Task Update_ChangesFields()
    {
        var service = GetService<EmailTemplateService>();
        var model = await service.Create(new SaveEmailTemplateModel { Name = "T", Subject = "s", Body = "b" });

        var updated = await service.Update(model.Id, new SaveEmailTemplateModel { Name = "T2", Subject = "s2", Body = "b2" });

        Assert.Equal("T2", updated.Name);
        Assert.Equal("s2", updated.Subject);
        Assert.Equal("b2", updated.Body);
    }

    [Fact]
    public async Task List_ReturnsEveryTemplate_OrderedByName()
    {
        var service = GetService<EmailTemplateService>();
        await service.Create(new SaveEmailTemplateModel { Name = "Zebra", Subject = "s", Body = "b" });
        await service.Create(new SaveEmailTemplateModel { Name = "Alpha", Subject = "s", Body = "b" });

        var list = (await service.List()).Items;

        Assert.Equal(["Alpha", "Zebra"], list.Select(x => x.Name));
    }

    /// <summary>TIER0-CHUNK9-SPEC.md §6: deleting a template succeeds even when it's a reason's
    /// default or referenced by historical sent emails — both FKs are SetNull, so no manual
    /// reference check exists in EmailTemplateService.Delete.</summary>
    [Fact]
    public async Task Delete_SucceedsAndNullsOutTheDefaultLink_WhenAnOutcomeReasonPointsAtIt()
    {
        var templateService = GetService<EmailTemplateService>();
        var reasonService = GetService<OutcomeReasonService>();

        var template = await templateService.Create(new SaveEmailTemplateModel { Name = "T", Subject = "s", Body = "b" });
        var reason = await reasonService.Create(new SaveOutcomeReasonModel
        {
            Name = "No fit",
            StageKind = StageKindConstants.Rejected,
            DefaultEmailTemplateId = template.Id,
        });

        await templateService.Delete(template.Id);

        var reloadedReason = await reasonService.Get(reason.Id);
        Assert.Null(reloadedReason.DefaultEmailTemplateId);
    }

    [Fact]
    public async Task Get_ThrowsForAnUnknownId()
        => await Assert.ThrowsAnyAsync<Exception>(() => GetService<EmailTemplateService>().Get(Guid.NewGuid()));
}
