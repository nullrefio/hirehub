using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class OfferDeclineReasonConfiguration : IEntityTypeConfiguration<OfferDeclineReason>
{
    public void Configure(EntityTypeBuilder<OfferDeclineReason> builder)
    {
    }
}
