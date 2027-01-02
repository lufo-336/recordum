using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Recordum.Core.Models;

namespace Recordum.Data.Configurations;

public sealed class ChartSeriesConfiguration : IEntityTypeConfiguration<ChartSeries>
{
    public void Configure(EntityTypeBuilder<ChartSeries> builder)
    {
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Label).HasMaxLength(200);
        builder.Property(s => s.Color).HasMaxLength(7);

        builder.HasOne(s => s.Chart)
            .WithMany(c => c.Series)
            .HasForeignKey(s => s.ChartId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(s => s.HabitNode)
            .WithMany()
            .HasForeignKey(s => s.HabitNodeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(s => s.Element)
            .WithMany()
            .HasForeignKey(s => s.ElementId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(s => s.Block)
            .WithMany()
            .HasForeignKey(s => s.BlockId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(s => new { s.ChartId, s.SortOrder });

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_chart_series_target", "element_id IS NULL OR block_id IS NULL");
            // In tutte le abitudini ci può stare un elemento o un blocco, non «le registrazioni».
            t.HasCheckConstraint("ck_chart_series_everywhere", "habit_node_id IS NOT NULL OR element_id IS NOT NULL OR block_id IS NOT NULL");
        });
    }
}
