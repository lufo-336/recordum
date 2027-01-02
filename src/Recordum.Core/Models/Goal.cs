using Recordum.Core.Enums;

namespace Recordum.Core.Models;

public sealed class Goal
{
    public Guid Id { get; set; }
    public Guid HabitNodeId { get; set; }
    public string Name { get; set; } = string.Empty;

    /// <summary>L'elemento che si somma. Con <see cref="BlockId"/> al suo posto si contano i giri di quel blocco; senza nessuno dei due, quante volte.</summary>
    public Guid? ElementId { get; set; }
    public Guid? BlockId { get; set; }
    public decimal TargetValue { get; set; }
    public GoalPeriodType PeriodType { get; set; }
    public DateOnly? PeriodStart { get; set; }
    public DateOnly? PeriodEnd { get; set; }
    public int? RollingDays { get; set; }

    /// <summary>Solo per un gruppo: le abitudini che contano, un elenco di id in JSON; null = tutte. Si legge con
    /// <see cref="Services.GroupGoalRule"/>.</summary>
    public string? CountedHabitsJson { get; set; }

    /// <summary>Solo per un gruppo: quante di quelle servono perché un giorno valga; null = tutte.</summary>
    public int? RequiredCount { get; set; }

    public bool IsClosed { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public long UpdatedAtMs { get; set; }

    public HabitNode HabitNode { get; set; } = null!;
    public Element? Element { get; set; }
    public Block? Block { get; set; }
}
