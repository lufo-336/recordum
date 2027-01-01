using Recordum.Core.Enums;
using Recordum.Core.Models;

namespace Recordum.Core.Bridge;

// Le forme che le schermate di oggi conoscono. Nel database non ci va niente di qui: i servizi del ponte le copiano da e verso le righe vere
// (Recordum.Data/Bridge/BridgeMaps.cs). Se ne vanno col ponte, al passo 5.

public sealed class HabitNode
{
    public Guid Id { get; set; }
    public Guid? ParentId { get; set; }
    public NodeType NodeType { get; set; }
    public HabitType? HabitType { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Color { get; set; } = "#808080";
    public string? Icon { get; set; }
    public int SortOrder { get; set; }
    public bool IsArchived { get; set; }
    public PinScope PinScope { get; set; }
    public int Priority { get; set; }
    public bool IsLocked { get; set; }
    public AiDataSharing AiDataSharing { get; set; } = AiDataSharing.None;
    public TimeOnly? ResetTime { get; set; }
    public string? CreatedByPluginId { get; set; }
    public string? UiPrefsJson { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public long UpdatedAtMs { get; set; }
    public DateTime? DeletedAt { get; set; }
}

public sealed class HabitConfig
{
    public Guid Id { get; set; }
    public Guid HabitNodeId { get; set; }
    public ScheduleType ScheduleType { get; set; }
    public string? ScheduleDaysJson { get; set; }
    public int? ScheduleWeeklyTarget { get; set; }
    public int? ScheduleEveryXDays { get; set; }
    public string? ScheduleMonthlyDaysJson { get; set; }
    public StreakMode StreakMode { get; set; }
    public StreakRecovery StreakRecovery { get; set; }
    public int? StreakToleranceMinutes { get; set; }
    public bool HasIntegratedTimer { get; set; }
    public TimerMode? TimerMode { get; set; }
    public int? TimerTargetSeconds { get; set; }
    public bool TimerAutoPrompt { get; set; }
    public int? RestTimerSeconds { get; set; }
    public bool SessionBaseTimer { get; set; }
    public int? SessionCountdownSeconds { get; set; }
    public int? SessionRepeatCount { get; set; }
    public string? NoteMarkerColor { get; set; }
    public bool QuickComplete { get; set; }
    public AiDataSharing AiDataSharing { get; set; } = AiDataSharing.None;
    public DateTime? StreakBrokenAt { get; set; }
    public bool Repeatable { get; set; }
    public string? SeriesLabelsJson { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public long UpdatedAtMs { get; set; }
}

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
    public bool HasIntegratedTimer { get; set; }
    public TimerMode? TimerMode { get; set; }
    public int? TimerTargetSeconds { get; set; }
    public bool TimerAutoPrompt { get; set; }
    public int? RestTimerSeconds { get; set; }
    public bool SessionBaseTimer { get; set; }
    public int? SessionCountdownSeconds { get; set; }
    public int? SessionRepeatCount { get; set; }
    public bool Repeatable { get; set; }
    public string? SeriesLabelsJson { get; set; }
    public long UpdatedAtMs { get; set; }
}

public sealed class MetricDefinition
{
    public Guid Id { get; set; }
    public Guid HabitNodeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public MetricType Type { get; set; }
    public Guid? UnitOfMeasureId { get; set; }
    public Guid? ScaleTemplateId { get; set; }
    public int SortOrder { get; set; }
    public long UpdatedAtMs { get; set; }

    /// <summary>L'unità, quando chi legge l'ha caricata. Solo in lettura: a salvare è <see cref="UnitOfMeasureId"/>.</summary>
    public UnitOfMeasure? UnitOfMeasure { get; set; }
}

public sealed class SegmentDefinition
{
    public Guid Id { get; set; }
    public Guid HabitNodeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Color { get; set; }
    public int SortOrder { get; set; }
    public bool IsRest { get; set; }
    public int? DurationSeconds { get; set; }
    public long UpdatedAtMs { get; set; }
}

public sealed class Completion
{
    public Guid Id { get; set; }
    public Guid HabitNodeId { get; set; }
    public DateTime CompletedAt { get; set; }
    public long CompletedAtMs { get; set; }
    public DateTime? StartedAt { get; set; }
    public long? StartedAtMs { get; set; }
    public DateTime? EndedAt { get; set; }
    public long? EndedAtMs { get; set; }
    public int? DurationSeconds { get; set; }
    public string? Notes { get; set; }
    public string? LastEditedDeviceName { get; set; }
    public bool IsRetroactive { get; set; }
    public long UpdatedAtMs { get; set; }
    public List<CompletionValue> Values { get; set; } = [];
    public List<CompletionSegment> Segments { get; set; } = [];
}

public sealed class CompletionValue
{
    public Guid Id { get; set; }
    public Guid CompletionId { get; set; }
    public Guid MetricDefinitionId { get; set; }
    public Guid? CompletionSegmentId { get; set; }
    public int SeriesIndex { get; set; }
    public long? ValueInteger { get; set; }
    public decimal? ValueDecimal { get; set; }
    public int? ValueSeconds { get; set; }
    public string? ValueText { get; set; }
    public long UpdatedAtMs { get; set; }
}

public sealed class CompletionSegment
{
    public Guid Id { get; set; }
    public Guid CompletionId { get; set; }
    public Guid SegmentDefinitionId { get; set; }
    public int SegmentIndex { get; set; }
    public DateTime StartedAt { get; set; }
    public long StartedAtMs { get; set; }
    public DateTime? EndedAt { get; set; }
    public long? EndedAtMs { get; set; }
    public int? DurationSeconds { get; set; }
    public bool IsManualEdit { get; set; }
    public string? Note { get; set; }
    public long UpdatedAtMs { get; set; }
}

public sealed class ActiveTimer
{
    public Guid Id { get; set; }
    public Guid HabitNodeId { get; set; }
    public long StartedAtMs { get; set; }
    public TimerMode TimerMode { get; set; }
    public int? SegmentIndex { get; set; }
    public long? PausedAtMs { get; set; }
    public long AccumulatedPausedMs { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public long UpdatedAtMs { get; set; }
}
