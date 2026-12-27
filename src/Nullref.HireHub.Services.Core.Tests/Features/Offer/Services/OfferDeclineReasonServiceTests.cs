using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Offer.Services;

public class OfferDeclineReasonServiceTests : TestBase
{
    private OfferDeclineReasonService BuildService() => GetService<OfferDeclineReasonService>();

    [Fact]
    public async Task Create_Succeeds()
    {
        var service = BuildService();
        var result = await service.Create(new SaveOfferDeclineReasonModel { Name = "Chose another offer" });
        Assert.Equal("Chose another offer", result.Name);
    }

    [Fact]
    public async Task Create_RejectsADuplicateName()
    {
        var service = BuildService();
        await service.Create(new SaveOfferDeclineReasonModel { Name = "Counteroffer accepted" });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.Create(new SaveOfferDeclineReasonModel { Name = "Counteroffer accepted" }));
    }

    [Fact]
    public async Task Delete_Succeeds()
    {
        var service = BuildService();
        var created = await service.Create(new SaveOfferDeclineReasonModel { Name = "Relocation fell through" });

        await service.Delete(created.Id);

        await Assert.ThrowsAnyAsync<Exception>(() => service.Get(created.Id));
    }
}
