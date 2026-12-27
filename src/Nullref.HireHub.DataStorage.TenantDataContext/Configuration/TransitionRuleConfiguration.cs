using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class TransitionRuleConfiguration : IEntityTypeConfiguration<TransitionRule>
{
    public void Configure(EntityTypeBuilder<TransitionRule> builder)
    {
        builder.PropertyJsonNeverNull(x => x.Config);
    }
}
