namespace Recordum.Core.Models;

/// <summary>Una volta che l'hai fatto. Quanto è durata, e da quando a quando, lo dicono i valori.</summary>
public sealed class Completion
{
    public Guid Id { get; set; }
    public Guid HabitNodeId { get; set; }
    public DateTime CompletedAt { get; set; }
    public long CompletedAtMs { get; set; }

    /// <summary>Come si chiama questa volta, se l'utente le ha dato un nome: «Notte», «Riscaldamento».</summary>
    public string? Label { get; set; }

    public bool IsRetroactive { get; set; }
    public long UpdatedAtMs { get; set; }

    public HabitNode HabitNode { get; set; } = null!;
    public List<CompletionValue> Values { get; set; } = [];
    public List<CompletionRound> Rounds { get; set; } = [];

    /// <summary>I testi dei suoi elementi e, senza elemento, la sua nota.</summary>
    public List<Note> Texts { get; set; } = [];
}
