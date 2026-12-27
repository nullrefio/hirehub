using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Configuration;

internal class HotlistItemConfiguration : IEntityTypeConfiguration<HotlistItem>
{
    public void Configure(EntityTypeBuilder<HotlistItem> builder)
    {
        // Exactly one target per row. num_nonnulls is PostgreSQL's own; the in-memory provider used by the tests ignores check constraints, so HotlistRules enforces the same rule in code.
        builder.ToTable(t => t.HasCheckConstraint("ck_hotlist_item_exactly_one_target", "num_nonnulls(candidate_id, job_id, client_contact_id) = 1"));

        // Every FK is Restrict (the repo-wide rule): the service removes a list's items before the list.
        builder.HasOne(x => x.Hotlist)
            .WithMany(x => x.Items)
            .HasForeignKey(x => x.HotlistId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Candidate)
            .WithMany()
            .HasForeignKey(x => x.CandidateId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Job)
            .WithMany()
            .HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ClientContact)
            .WithMany()
            .HasForeignKey(x => x.ClientContactId)
            .OnDelete(DeleteBehavior.Restrict);

        // A target appears once per list. Nulls are distinct (the default), so the rows of the other kinds do not collide.
        builder.HasIndex(x => new { x.HotlistId, x.CandidateId }).IsUnique();
        builder.HasIndex(x => new { x.HotlistId, x.JobId }).IsUnique();
        builder.HasIndex(x => new { x.HotlistId, x.ClientContactId }).IsUnique();

        // "Which hotlists is this candidate / job / contact on", and the list's own order.
        builder.HasIndex(x => x.CandidateId);
        builder.HasIndex(x => x.JobId);
        builder.HasIndex(x => x.ClientContactId);
        builder.HasIndex(x => new { x.HotlistId, x.Ordinal });
    }
}
