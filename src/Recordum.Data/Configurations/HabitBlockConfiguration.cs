using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Recordum.Core.Models;

namespace Recordum.Data.Configurations;

public sealed class HabitBlockConfiguration : IEntityTypeConfiguration<HabitBlock>
{
    public void Configure(EntityTypeBuilder<HabitBlock> builder)
    {
        builder.HasKey(l => new { l.HabitNodeId, l.BlockId });

        builder.HasOne(l => l.HabitNode)
            .WithMany(n => n.Blocks)
            .HasForeignKey(l => l.HabitNodeId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(l => l.Block)
            .WithMany()
            .HasForeignKey(l => l.BlockId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => l.BlockId);
    }
}
