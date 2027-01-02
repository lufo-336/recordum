using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Recordum.Core.Models;

namespace Recordum.Data.Configurations;

public sealed class BlockConfiguration : IEntityTypeConfiguration<Block>
{
    public void Configure(EntityTypeBuilder<Block> builder)
    {
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Name).IsRequired().HasMaxLength(100);
        builder.Property(b => b.RepeatKind).HasConversion<string>().HasMaxLength(16);

        builder.HasOne<Block>()
            .WithMany()
            .HasForeignKey(b => b.OriginBlockId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.ToTable(t => t.HasCheckConstraint("ck_block_repeat",
            "(repeat_kind = 'Usual' AND repeat_count IS NOT NULL AND repeat_count >= 1) OR (repeat_kind IN ('Once','Free') AND repeat_count IS NULL)"));
    }
}
