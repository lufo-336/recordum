using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Recordum.Core.Models;

namespace Recordum.Data.Configurations;

public sealed class NoteConfiguration : IEntityTypeConfiguration<Note>
{
    public void Configure(EntityTypeBuilder<Note> builder)
    {
        builder.HasKey(n => n.Id);
        // BodyMd has no max length (TEXT column)
        builder.Property(n => n.LastEditedDeviceName).HasMaxLength(200);

        builder.HasOne(n => n.HabitNode)
            .WithMany(h => h.Notes)
            .HasForeignKey(n => n.HabitNodeId)
            .OnDelete(DeleteBehavior.Restrict);

        // SetNull: chi cancella una registrazione cancella anche i suoi testi (NoteRows); quello che nel frattempo è cambiato altrove resta, come nota libera.
        // «Un giro vuole la sua registrazione» non è un CHECK: la cancellazione li svuota uno alla volta, e fallirebbe a metà.
        builder.HasOne(n => n.Completion)
            .WithMany(c => c.Texts)
            .HasForeignKey(n => n.CompletionId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(n => n.CompletionRound)
            .WithMany()
            .HasForeignKey(n => n.CompletionRoundId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(n => n.Element)
            .WithMany()
            .HasForeignKey(n => n.ElementId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(n => new { n.HabitNodeId, n.CreatedAt });
        builder.HasIndex(n => new { n.HabitNodeId, n.TargetDate });
        builder.HasIndex(n => n.CompletionId);
        builder.HasIndex(n => n.CompletionRoundId);
        builder.HasIndex(n => n.ElementId);
    }
}
