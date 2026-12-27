using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> builder)
    {
        // Intentionally empty: the participant and message navigations are configured from their
        // child sides (ConversationParticipantConfiguration, MessageConfiguration), and TicketId is
        // a bare Guid, not a foreign key (see Conversation).
    }
}
