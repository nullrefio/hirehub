using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class ConversationParticipantConfiguration : IEntityTypeConfiguration<ConversationParticipant>
{
    public void Configure(EntityTypeBuilder<ConversationParticipant> builder)
    {
        // Restrict everywhere: messaging rows are only ever removed explicitly, by
        // RetentionPurgeService (which deletes leaves first), never by a cascade.
        builder.HasOne(x => x.Conversation)
            .WithMany(x => x.ParticipantList)
            .HasForeignKey(x => x.ConversationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Party)
            .WithMany(x => x.ConversationParticipantList)
            .HasForeignKey(x => x.PartyId)
            .OnDelete(DeleteBehavior.Restrict);

        // One membership per party per conversation; also the index that serves the ConversationId
        // foreign key. Fluent because a named composite [Indexed] drops isUnique (northwindtherapy
        // hit the same Nullref.EFCore.Extensions limitation).
        builder.HasIndex(x => new { x.ConversationId, x.PartyId })
            .IsUnique();
    }
}
