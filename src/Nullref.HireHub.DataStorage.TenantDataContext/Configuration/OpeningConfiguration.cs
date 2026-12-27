using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class OpeningConfiguration : IEntityTypeConfiguration<Opening>
{
    public void Configure(EntityTypeBuilder<Opening> builder)
    {
        // "open, unfilled Openings on this Job"

        builder.HasOne(x => x.Job)
            .WithMany()
            .HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Cascade); // an Opening lives and dies with its Job, same as JobEvent

        // FilledByTicketId is a bare Guid, no FK — Opening and Ticket are both in this same
        // schema so an FK is *possible* here (unlike CandidateDemographic's cross-context case),
        // but Ticket.Delete already removes its own history rows explicitly rather than relying
        // on cascade (Services.Core/AGENTS.md), and an Opening that outlives the Ticket that
        // filled it is a real, useful state (the hire record on the Opening; the Ticket row is
        // gone) — a Restrict FK would block that Ticket delete for no benefit. Leave it
        // unconstrained, same reasoning already applied to
        // TicketStageTransition.ActorUserId/JobRoleActor.UserId.
    }
}
