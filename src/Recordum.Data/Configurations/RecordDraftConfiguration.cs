using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Recordum.Core.Models;

namespace Recordum.Data.Configurations;

internal sealed class RecordDraftConfiguration : IEntityTypeConfiguration<RecordDraft>
{
    public void Configure(EntityTypeBuilder<RecordDraft> b)
    {
        b.ToTable("record_drafts");
        b.HasKey(d => d.HabitNodeId);
        b.Property(d => d.HabitNodeId).ValueGeneratedNever();
        b.Property(d => d.PayloadJson).IsRequired();

        b.HasOne(d => d.HabitNode)
            .WithOne()
            .HasForeignKey<RecordDraft>(d => d.HabitNodeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
