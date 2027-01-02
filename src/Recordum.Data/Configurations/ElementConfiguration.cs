using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Recordum.Core.Models;

namespace Recordum.Data.Configurations;

public sealed class ElementConfiguration : IEntityTypeConfiguration<Element>
{
    public void Configure(EntityTypeBuilder<Element> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Name).HasMaxLength(100);
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(e => e.Look).HasConversion<string>().HasMaxLength(16);
        builder.Property(e => e.Step).HasPrecision(18, 6);

        builder.HasOne(e => e.HabitNode)
            .WithMany(n => n.Elements)
            .HasForeignKey(e => e.HabitNodeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Block)
            .WithMany(b => b.Elements)
            .HasForeignKey(e => e.BlockId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.UnitOfMeasure)
            .WithMany()
            .HasForeignKey(e => e.UnitOfMeasureId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.ScaleTemplate)
            .WithMany(s => s.Elements)
            .HasForeignKey(e => e.ScaleTemplateId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Element>()
            .WithMany()
            .HasForeignKey(e => e.OriginElementId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(e => new { e.HabitNodeId, e.SortOrder });
        builder.HasIndex(e => new { e.BlockId, e.SortOrder });

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_element_owner", "(habit_node_id IS NULL) <> (block_id IS NULL)");
            t.HasCheckConstraint("ck_element_kind", "kind IN ('Time','Quantity','Rating','Text','Elapsed')");
            t.HasCheckConstraint("ck_element_kind_fields",
                "(kind = 'Rating') = (scale_template_id IS NOT NULL) " +
                "AND (kind = 'Rating' OR look IS NULL) AND (look IS NULL OR look IN ('Steps','Slider','List')) " +
                "AND (kind IN ('Time','Quantity') OR unit_of_measure_id IS NULL) " +
                "AND (kind = 'Quantity' OR (is_counted = 0 AND step IS NULL AND has_decimals = 0)) " +
                "AND (kind <> 'Elapsed' OR block_id IS NULL)");
        });
    }
}
