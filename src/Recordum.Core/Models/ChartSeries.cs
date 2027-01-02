namespace Recordum.Core.Models;

public sealed class ChartSeries
{
    public Guid Id { get; set; }
    public Guid ChartId { get; set; }

    /// <summary>Null = in tutte le abitudini che hanno quell'elemento o quel blocco, sommate.</summary>
    public Guid? HabitNodeId { get; set; }

    /// <summary>Con <see cref="BlockId"/> al suo posto si contano i giri di quel blocco; senza nessuno dei due, quante volte.</summary>
    public Guid? ElementId { get; set; }
    public Guid? BlockId { get; set; }
    public string? Label { get; set; }
    public string? Color { get; set; }
    public int SortOrder { get; set; }
    public long UpdatedAtMs { get; set; }

    public Chart Chart { get; set; } = null!;
    public HabitNode? HabitNode { get; set; }
    public Element? Element { get; set; }
    public Block? Block { get; set; }
}
