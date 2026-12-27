using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class PipelineStageConfiguration : IEntityTypeConfiguration<PipelineStage>
{
    public void Configure(EntityTypeBuilder<PipelineStage> builder)
    {
        // Ordinal is the board position and must be unique within a pipeline — forward/backward
        // move detection and skipped-stage computation both compare it.
        // Reports filter on Kind constantly ("is this candidate still live"), never on Name.
    }
}
