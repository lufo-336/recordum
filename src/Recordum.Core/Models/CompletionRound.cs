namespace Recordum.Core.Models;

/// <summary>Una ripetizione di un blocco dentro una registrazione. Esiste anche senza valori: la volta conta comunque.</summary>
public sealed class CompletionRound
{
    public Guid Id { get; set; }
    public Guid CompletionId { get; set; }
    public Guid BlockId { get; set; }

    /// <summary>Due dispositivi possono scrivere lo stesso numero: chi legge ordina per (<see cref="RoundIndex"/>, <see cref="Id"/>).</summary>
    public int RoundIndex { get; set; }

    public long UpdatedAtMs { get; set; }

    public Completion Completion { get; set; } = null!;
    public Block Block { get; set; } = null!;
    public List<CompletionValue> Values { get; set; } = [];
}
