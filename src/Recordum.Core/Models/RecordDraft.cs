namespace Recordum.Core.Models;

/// <summary>Quello che è già preso e non ancora registrato: una per abitudine. È di questo dispositivo: non viaggia con «Unisci» e non finisce nell'export.</summary>
public sealed class RecordDraft
{
    public Guid HabitNodeId { get; set; }

    /// <summary><c>{ "v": 1, "times": [{ "element", "round", "seconds", "started_at_ms", "ended_at_ms", "paused_seconds" }] }</c></summary>
    public string PayloadJson { get; set; } = string.Empty;

    public long UpdatedAtMs { get; set; }

    public HabitNode HabitNode { get; set; } = null!;
}
