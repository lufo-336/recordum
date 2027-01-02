using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Recordum.Core.Models;

namespace Recordum.Data.Configurations;

public sealed class CompletionRoundConfiguration : IEntityTypeConfiguration<CompletionRound>
{
    public void Configure(EntityTypeBuilder<CompletionRound> builder)
    {
        builder.HasKey(r => r.Id);

        builder.HasOne(r => r.Completion)
            .WithMany(c => c.Rounds)
            .HasForeignKey(r => r.CompletionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(r => r.Block)
            .WithMany()
            .HasForeignKey(r => r.BlockId)
            .OnDelete(DeleteBehavior.Restrict);

        // Non unico: due dispositivi possono aggiungere lo stesso giro alla stessa registrazione.
        builder.HasIndex(r => new { r.CompletionId, r.RoundIndex });
        builder.HasIndex(r => r.BlockId);
    }
}
