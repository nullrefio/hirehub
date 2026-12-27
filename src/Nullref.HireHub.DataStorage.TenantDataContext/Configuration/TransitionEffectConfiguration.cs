using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class TransitionEffectConfiguration : IEntityTypeConfiguration<TransitionEffect>
{
    public void Configure(EntityTypeBuilder<TransitionEffect> builder)
    {
        builder.PropertyJsonNeverNull(x => x.Config);
    }
}
