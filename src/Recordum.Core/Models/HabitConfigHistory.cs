using Recordum.Core.Enums;

namespace Recordum.Core.Models;

public sealed class HabitConfigHistory
{
    public Guid Id { get; set; }
    public Guid HabitNodeId { get; set; }
    public DateTime ValidFrom { get; set; }
    public DateTime? ValidUntil { get; set; }

    public ScheduleType ScheduleType { get; set; }
    public string? ScheduleDaysJson { get; set; }
    public int? ScheduleWeeklyTarget { get; set; }
    public int? ScheduleEveryXDays { get; set; }
    public string? ScheduleMonthlyDaysJson { get; set; }

    public StreakMode StreakMode { get; set; }
    public StreakRecovery StreakRecovery { get; set; }
    public int? StreakToleranceMinutes { get; set; }

    public bool Repeatable { get; set; }
    public string? SeriesLabelsJson { get; set; }
    public long UpdatedAtMs { get; set; }

    public HabitNode HabitNode { get; set; } = null!;
}
