using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Offer.Services;

/// <summary>TIER0-CHUNK11B-SPEC.md §0 Decision 6/7 — the OfferLetterTokens allow-list validation
/// and Version incrementing on Update.</summary>
public class OfferLetterTemplateServiceTests : TestBase
{
    private OfferLetterTemplateService BuildService() => GetService<OfferLetterTemplateService>();

    [Fact]
    public async Task Create_SucceedsWithOnlyAllowedTokens()
    {
        var service = BuildService();

        var result = await service.Create(new SaveOfferLetterTemplateModel
        {
            Name = $"template-{Guid.NewGuid():N}",
            Subject = "Offer from {{company.name}}",
            Body = "Dear {{candidate.first_name}} {{candidate.last_name}}, we're offering {{offer.compensation}} for {{job.title}}, starting {{offer.start_date}}.",
        });

        Assert.Equal(1, result.Version);
    }

    [Fact]
    public async Task Create_RejectsAnUnrecognizedToken()
    {
        var service = BuildService();

        await Assert.ThrowsAnyAsync<Exception>(() => service.Create(new SaveOfferLetterTemplateModel
        {
            Name = $"template-{Guid.NewGuid():N}",
            Subject = "Offer from {{company.name}}",
            Body = "Dear {{candidate.nickname}}, congratulations!",
        }));
    }

    [Fact]
    public async Task Update_IncrementsVersion()
    {
        var service = BuildService();
        var created = await service.Create(new SaveOfferLetterTemplateModel
        {
            Name = $"template-{Guid.NewGuid():N}",
            Subject = "Offer",
            Body = "Dear {{candidate.first_name}}.",
        });

        var updated = await service.Update(created.Id, new SaveOfferLetterTemplateModel
        {
            Name = created.Name,
            Subject = "Updated offer",
            Body = "Dear {{candidate.first_name}}, updated.",
        });

        Assert.Equal(2, updated.Version);

        var updatedAgain = await service.Update(created.Id, new SaveOfferLetterTemplateModel
        {
            Name = created.Name,
            Subject = "Updated offer again",
            Body = "Dear {{candidate.first_name}}, updated again.",
        });

        Assert.Equal(3, updatedAgain.Version);
    }

    [Fact]
    public async Task Create_RejectsADuplicateName()
    {
        var service = BuildService();
        var name = $"template-{Guid.NewGuid():N}";
        await service.Create(new SaveOfferLetterTemplateModel { Name = name, Subject = "s", Body = "b" });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.Create(new SaveOfferLetterTemplateModel { Name = name, Subject = "s2", Body = "b2" }));
    }
}
