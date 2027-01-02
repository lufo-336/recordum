namespace Recordum.Core.Models;

public sealed class ActiveTimer
{
    public Guid Id { get; set; }
    public Guid HabitNodeId { get; set; }

    /// <summary>Il tempo che sta misurando. Null se l'abitudine non ne ha uno suo, o se un altro dispositivo l'ha cancellato.</summary>
    public Guid? ElementId { get; set; }

    /// <summary>In quale giro, da 0.</summary>
    public int RoundIndex { get; set; }

    public long StartedAtMs { get; set; }
    public long? PausedAtMs { get; set; }
    public long AccumulatedPausedMs { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public long UpdatedAtMs { get; set; }

    public HabitNode HabitNode { get; set; } = null!;
    public Element? Element { get; set; }
}
