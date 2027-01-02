using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Recordum.Core.Models;

namespace Recordum.Data.Configurations;

public sealed class CompletionValueConfiguration : IEntityTypeConfiguration<CompletionValue>
{
    public void Configure(EntityTypeBuilder<CompletionValue> builder)
    {
        builder.HasKey(v => v.Id);
        builder.Property(v => v.ValueText).HasMaxLength(2000);
        builder.Property(v => v.ValueDecimal).HasPrecision(18, 6);

        builder.HasOne(v => v.Completion)
            .WithMany(c => c.Values)
            .HasForeignKey(v => v.CompletionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(v => v.Element)
            .WithMany()
            .HasForeignKey(v => v.ElementId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(v => v.CompletionRound)
            .WithMany(r => r.Values)
            .HasForeignKey(v => v.CompletionRoundId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(v => v.CompletionId);
        builder.HasIndex(v => v.ElementId);
        builder.HasIndex(v => v.CompletionRoundId);

        builder.ToTable(t => t.HasCheckConstraint("ck_completion_value_one",
            "(value_decimal IS NOT NULL) + (value_seconds IS NOT NULL) + (value_text IS NOT NULL) = 1"));
    }
}
