using Nullref.HireHub.Services.Core.Features.SourceSpend.Models;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.SourceSpend.Utilities;

public static class Extensions
{
    public static SourceSpendCellModel ToCellModel(this TenantEntity.SourceSpend entity) => new()
    {
        Id = entity.Id,
        Month = entity.Month,
        Amount = entity.Amount,
        Currency = entity.Currency,
        Note = entity.Note,
    };
}
