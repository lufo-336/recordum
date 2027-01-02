namespace Recordum.Core.Models;

/// <summary>Un blocco dentro un'abitudine: ci sta una volta sola.</summary>
public sealed class HabitBlock
{
    public Guid HabitNodeId { get; set; }
    public Guid BlockId { get; set; }

    /// <summary>La stessa numerazione degli elementi sciolti dell'abitudine.</summary>
    public int SortOrder { get; set; }

    /// <summary>Quando è stato tolto da questa abitudine. I giri registrati restano.</summary>
    public DateTime? RemovedAt { get; set; }

    public long UpdatedAtMs { get; set; }

    public HabitNode HabitNode { get; set; } = null!;
    public Block Block { get; set; } = null!;
}
