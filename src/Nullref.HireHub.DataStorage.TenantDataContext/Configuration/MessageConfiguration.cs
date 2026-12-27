using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.HasOne(x => x.Conversation)
            .WithMany(x => x.MessageList)
            .HasForeignKey(x => x.ConversationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.SenderParty)
            .WithMany(x => x.SentMessageList)
            .HasForeignKey(x => x.SenderPartyId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
