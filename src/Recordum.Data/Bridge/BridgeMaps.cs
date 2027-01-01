using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Bridge;

/// <summary>Le copie fra le righe del database e le forme che le schermate di oggi conoscono, nei due versi. Una proprietà senza la sua copia la trova
/// <c>BridgeMapsTests</c>, per riflessione.</summary>
internal static class BridgeMaps
{
    public static Old.HabitNode ToOld(this HabitNode row) => CopyTo(row, new Old.HabitNode());

    public static HabitNode ToRow(this Old.HabitNode old) => CopyTo(old, new HabitNode());

    public static Old.HabitNode CopyTo(this HabitNode from, Old.HabitNode to)
    {
        to.Id = from.Id;
        to.ParentId = from.ParentId;
        to.NodeType = from.NodeType;
        to.HabitType = from.HabitType;
        to.Name = from.Name;
        to.Description = from.Description;
        to.Color = from.Color;
        to.Icon = from.Icon;
        to.SortOrder = from.SortOrder;
        to.IsArchived = from.IsArchived;
        to.PinScope = from.PinScope;
        to.Priority = from.Priority;
        to.IsLocked = from.IsLocked;
        to.AiDataSharing = from.AiDataSharing;
        to.ResetTime = from.ResetTime;
        to.CreatedByPluginId = from.CreatedByPluginId;
        to.UiPrefsJson = from.UiPrefsJson;
        to.CreatedAt = from.CreatedAt;
        to.UpdatedAt = from.UpdatedAt;
        to.UpdatedAtMs = from.UpdatedAtMs;
        to.DeletedAt = from.DeletedAt;
        return to;
    }

    public static HabitNode CopyTo(this Old.HabitNode from, HabitNode to)
    {
        to.Id = from.Id;
        to.ParentId = from.ParentId;
        to.NodeType = from.NodeType;
        to.HabitType = from.HabitType;
        to.Name = from.Name;
        to.Description = from.Description;
        to.Color = from.Color;
        to.Icon = from.Icon;
        to.SortOrder = from.SortOrder;
        to.IsArchived = from.IsArchived;
        to.PinScope = from.PinScope;
        to.Priority = from.Priority;
        to.IsLocked = from.IsLocked;
        to.AiDataSharing = from.AiDataSharing;
        to.ResetTime = from.ResetTime;
        to.CreatedByPluginId = from.CreatedByPluginId;
        to.UiPrefsJson = from.UiPrefsJson;
        to.CreatedAt = from.CreatedAt;
        to.UpdatedAt = from.UpdatedAt;
        to.UpdatedAtMs = from.UpdatedAtMs;
        to.DeletedAt = from.DeletedAt;
        return to;
    }

    public static Old.HabitConfig ToOld(this HabitConfig row) => CopyTo(row, new Old.HabitConfig());

    public static HabitConfig ToRow(this Old.HabitConfig old) => CopyTo(old, new HabitConfig());

    public static Old.HabitConfig CopyTo(this HabitConfig from, Old.HabitConfig to)
    {
        to.Id = from.Id;
        to.HabitNodeId = from.HabitNodeId;
        to.ScheduleType = from.ScheduleType;
        to.ScheduleDaysJson = from.ScheduleDaysJson;
        to.ScheduleWeeklyTarget = from.ScheduleWeeklyTarget;
        to.ScheduleEveryXDays = from.ScheduleEveryXDays;
        to.ScheduleMonthlyDaysJson = from.ScheduleMonthlyDaysJson;
        to.StreakMode = from.StreakMode;
        to.StreakRecovery = from.StreakRecovery;
        to.StreakToleranceMinutes = from.StreakToleranceMinutes;
        to.HasIntegratedTimer = from.HasIntegratedTimer;
        to.TimerMode = from.TimerMode;
        to.TimerTargetSeconds = from.TimerTargetSeconds;
        to.TimerAutoPrompt = from.TimerAutoPrompt;
        to.RestTimerSeconds = from.RestTimerSeconds;
        to.SessionBaseTimer = from.SessionBaseTimer;
        to.SessionCountdownSeconds = from.SessionCountdownSeconds;
        to.SessionRepeatCount = from.SessionRepeatCount;
        to.NoteMarkerColor = from.NoteMarkerColor;
        to.QuickComplete = from.QuickComplete;
        to.AiDataSharing = from.AiDataSharing;
        to.StreakBrokenAt = from.StreakBrokenAt;
        to.Repeatable = from.Repeatable;
        to.SeriesLabelsJson = from.SeriesLabelsJson;
        to.CreatedAt = from.CreatedAt;
        to.UpdatedAt = from.UpdatedAt;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    public static HabitConfig CopyTo(this Old.HabitConfig from, HabitConfig to)
    {
        to.Id = from.Id;
        to.HabitNodeId = from.HabitNodeId;
        to.ScheduleType = from.ScheduleType;
        to.ScheduleDaysJson = from.ScheduleDaysJson;
        to.ScheduleWeeklyTarget = from.ScheduleWeeklyTarget;
        to.ScheduleEveryXDays = from.ScheduleEveryXDays;
        to.ScheduleMonthlyDaysJson = from.ScheduleMonthlyDaysJson;
        to.StreakMode = from.StreakMode;
        to.StreakRecovery = from.StreakRecovery;
        to.StreakToleranceMinutes = from.StreakToleranceMinutes;
        to.HasIntegratedTimer = from.HasIntegratedTimer;
        to.TimerMode = from.TimerMode;
        to.TimerTargetSeconds = from.TimerTargetSeconds;
        to.TimerAutoPrompt = from.TimerAutoPrompt;
        to.RestTimerSeconds = from.RestTimerSeconds;
        to.SessionBaseTimer = from.SessionBaseTimer;
        to.SessionCountdownSeconds = from.SessionCountdownSeconds;
        to.SessionRepeatCount = from.SessionRepeatCount;
        to.NoteMarkerColor = from.NoteMarkerColor;
        to.QuickComplete = from.QuickComplete;
        to.AiDataSharing = from.AiDataSharing;
        to.StreakBrokenAt = from.StreakBrokenAt;
        to.Repeatable = from.Repeatable;
        to.SeriesLabelsJson = from.SeriesLabelsJson;
        to.CreatedAt = from.CreatedAt;
        to.UpdatedAt = from.UpdatedAt;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    public static Old.HabitConfigHistory ToOld(this HabitConfigHistory row) => CopyTo(row, new Old.HabitConfigHistory());

    public static HabitConfigHistory ToRow(this Old.HabitConfigHistory old) => CopyTo(old, new HabitConfigHistory());

    public static Old.HabitConfigHistory CopyTo(this HabitConfigHistory from, Old.HabitConfigHistory to)
    {
        to.Id = from.Id;
        to.HabitNodeId = from.HabitNodeId;
        to.ValidFrom = from.ValidFrom;
        to.ValidUntil = from.ValidUntil;
        to.ScheduleType = from.ScheduleType;
        to.ScheduleDaysJson = from.ScheduleDaysJson;
        to.ScheduleWeeklyTarget = from.ScheduleWeeklyTarget;
        to.ScheduleEveryXDays = from.ScheduleEveryXDays;
        to.ScheduleMonthlyDaysJson = from.ScheduleMonthlyDaysJson;
        to.StreakMode = from.StreakMode;
        to.StreakRecovery = from.StreakRecovery;
        to.StreakToleranceMinutes = from.StreakToleranceMinutes;
        to.HasIntegratedTimer = from.HasIntegratedTimer;
        to.TimerMode = from.TimerMode;
        to.TimerTargetSeconds = from.TimerTargetSeconds;
        to.TimerAutoPrompt = from.TimerAutoPrompt;
        to.RestTimerSeconds = from.RestTimerSeconds;
        to.SessionBaseTimer = from.SessionBaseTimer;
        to.SessionCountdownSeconds = from.SessionCountdownSeconds;
        to.SessionRepeatCount = from.SessionRepeatCount;
        to.Repeatable = from.Repeatable;
        to.SeriesLabelsJson = from.SeriesLabelsJson;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    public static HabitConfigHistory CopyTo(this Old.HabitConfigHistory from, HabitConfigHistory to)
    {
        to.Id = from.Id;
        to.HabitNodeId = from.HabitNodeId;
        to.ValidFrom = from.ValidFrom;
        to.ValidUntil = from.ValidUntil;
        to.ScheduleType = from.ScheduleType;
        to.ScheduleDaysJson = from.ScheduleDaysJson;
        to.ScheduleWeeklyTarget = from.ScheduleWeeklyTarget;
        to.ScheduleEveryXDays = from.ScheduleEveryXDays;
        to.ScheduleMonthlyDaysJson = from.ScheduleMonthlyDaysJson;
        to.StreakMode = from.StreakMode;
        to.StreakRecovery = from.StreakRecovery;
        to.StreakToleranceMinutes = from.StreakToleranceMinutes;
        to.HasIntegratedTimer = from.HasIntegratedTimer;
        to.TimerMode = from.TimerMode;
        to.TimerTargetSeconds = from.TimerTargetSeconds;
        to.TimerAutoPrompt = from.TimerAutoPrompt;
        to.RestTimerSeconds = from.RestTimerSeconds;
        to.SessionBaseTimer = from.SessionBaseTimer;
        to.SessionCountdownSeconds = from.SessionCountdownSeconds;
        to.SessionRepeatCount = from.SessionRepeatCount;
        to.Repeatable = from.Repeatable;
        to.SeriesLabelsJson = from.SeriesLabelsJson;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    public static Old.MetricDefinition ToOld(this MetricDefinition row)
    {
        var old = CopyTo(row, new Old.MetricDefinition());
        old.UnitOfMeasure = row.UnitOfMeasure;
        return old;
    }

    public static MetricDefinition ToRow(this Old.MetricDefinition old) => CopyTo(old, new MetricDefinition());

    public static Old.MetricDefinition CopyTo(this MetricDefinition from, Old.MetricDefinition to)
    {
        to.Id = from.Id;
        to.HabitNodeId = from.HabitNodeId;
        to.Name = from.Name;
        to.Type = from.Type;
        to.UnitOfMeasureId = from.UnitOfMeasureId;
        to.ScaleTemplateId = from.ScaleTemplateId;
        to.SortOrder = from.SortOrder;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    public static MetricDefinition CopyTo(this Old.MetricDefinition from, MetricDefinition to)
    {
        to.Id = from.Id;
        to.HabitNodeId = from.HabitNodeId;
        to.Name = from.Name;
        to.Type = from.Type;
        to.UnitOfMeasureId = from.UnitOfMeasureId;
        to.ScaleTemplateId = from.ScaleTemplateId;
        to.SortOrder = from.SortOrder;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    public static Old.SegmentDefinition ToOld(this SegmentDefinition row) => CopyTo(row, new Old.SegmentDefinition());

    public static SegmentDefinition ToRow(this Old.SegmentDefinition old) => CopyTo(old, new SegmentDefinition());

    public static Old.SegmentDefinition CopyTo(this SegmentDefinition from, Old.SegmentDefinition to)
    {
        to.Id = from.Id;
        to.HabitNodeId = from.HabitNodeId;
        to.Name = from.Name;
        to.Color = from.Color;
        to.SortOrder = from.SortOrder;
        to.IsRest = from.IsRest;
        to.DurationSeconds = from.DurationSeconds;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    public static SegmentDefinition CopyTo(this Old.SegmentDefinition from, SegmentDefinition to)
    {
        to.Id = from.Id;
        to.HabitNodeId = from.HabitNodeId;
        to.Name = from.Name;
        to.Color = from.Color;
        to.SortOrder = from.SortOrder;
        to.IsRest = from.IsRest;
        to.DurationSeconds = from.DurationSeconds;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    /// <summary>Con i valori e gli intervalli che chi legge ha caricato.</summary>
    public static Old.Completion ToOld(this Completion row)
    {
        var old = CopyTo(row, new Old.Completion());
        old.Values.AddRange(row.Values.Select(ToOld));
        old.Segments.AddRange(row.Segments.Select(ToOld));
        return old;
    }

    public static Completion ToRow(this Old.Completion old) => CopyTo(old, new Completion());

    public static Old.Completion CopyTo(this Completion from, Old.Completion to)
    {
        to.Id = from.Id;
        to.HabitNodeId = from.HabitNodeId;
        to.CompletedAt = from.CompletedAt;
        to.CompletedAtMs = from.CompletedAtMs;
        to.StartedAt = from.StartedAt;
        to.StartedAtMs = from.StartedAtMs;
        to.EndedAt = from.EndedAt;
        to.EndedAtMs = from.EndedAtMs;
        to.DurationSeconds = from.DurationSeconds;
        to.Notes = from.Notes;
        to.LastEditedDeviceName = from.LastEditedDeviceName;
        to.IsRetroactive = from.IsRetroactive;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    public static Completion CopyTo(this Old.Completion from, Completion to)
    {
        to.Id = from.Id;
        to.HabitNodeId = from.HabitNodeId;
        to.CompletedAt = from.CompletedAt;
        to.CompletedAtMs = from.CompletedAtMs;
        to.StartedAt = from.StartedAt;
        to.StartedAtMs = from.StartedAtMs;
        to.EndedAt = from.EndedAt;
        to.EndedAtMs = from.EndedAtMs;
        to.DurationSeconds = from.DurationSeconds;
        to.Notes = from.Notes;
        to.LastEditedDeviceName = from.LastEditedDeviceName;
        to.IsRetroactive = from.IsRetroactive;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    public static Old.CompletionValue ToOld(this CompletionValue row) => CopyTo(row, new Old.CompletionValue());

    public static CompletionValue ToRow(this Old.CompletionValue old) => CopyTo(old, new CompletionValue());

    public static Old.CompletionValue CopyTo(this CompletionValue from, Old.CompletionValue to)
    {
        to.Id = from.Id;
        to.CompletionId = from.CompletionId;
        to.MetricDefinitionId = from.MetricDefinitionId;
        to.CompletionSegmentId = from.CompletionSegmentId;
        to.SeriesIndex = from.SeriesIndex;
        to.ValueInteger = from.ValueInteger;
        to.ValueDecimal = from.ValueDecimal;
        to.ValueSeconds = from.ValueSeconds;
        to.ValueText = from.ValueText;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    public static CompletionValue CopyTo(this Old.CompletionValue from, CompletionValue to)
    {
        to.Id = from.Id;
        to.CompletionId = from.CompletionId;
        to.MetricDefinitionId = from.MetricDefinitionId;
        to.CompletionSegmentId = from.CompletionSegmentId;
        to.SeriesIndex = from.SeriesIndex;
        to.ValueInteger = from.ValueInteger;
        to.ValueDecimal = from.ValueDecimal;
        to.ValueSeconds = from.ValueSeconds;
        to.ValueText = from.ValueText;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    public static Old.CompletionSegment ToOld(this CompletionSegment row) => CopyTo(row, new Old.CompletionSegment());

    public static CompletionSegment ToRow(this Old.CompletionSegment old) => CopyTo(old, new CompletionSegment());

    public static Old.CompletionSegment CopyTo(this CompletionSegment from, Old.CompletionSegment to)
    {
        to.Id = from.Id;
        to.CompletionId = from.CompletionId;
        to.SegmentDefinitionId = from.SegmentDefinitionId;
        to.SegmentIndex = from.SegmentIndex;
        to.StartedAt = from.StartedAt;
        to.StartedAtMs = from.StartedAtMs;
        to.EndedAt = from.EndedAt;
        to.EndedAtMs = from.EndedAtMs;
        to.DurationSeconds = from.DurationSeconds;
        to.IsManualEdit = from.IsManualEdit;
        to.Note = from.Note;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    public static CompletionSegment CopyTo(this Old.CompletionSegment from, CompletionSegment to)
    {
        to.Id = from.Id;
        to.CompletionId = from.CompletionId;
        to.SegmentDefinitionId = from.SegmentDefinitionId;
        to.SegmentIndex = from.SegmentIndex;
        to.StartedAt = from.StartedAt;
        to.StartedAtMs = from.StartedAtMs;
        to.EndedAt = from.EndedAt;
        to.EndedAtMs = from.EndedAtMs;
        to.DurationSeconds = from.DurationSeconds;
        to.IsManualEdit = from.IsManualEdit;
        to.Note = from.Note;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    public static Old.ActiveTimer ToOld(this ActiveTimer row) => CopyTo(row, new Old.ActiveTimer());

    public static ActiveTimer ToRow(this Old.ActiveTimer old) => CopyTo(old, new ActiveTimer());

    public static Old.ActiveTimer CopyTo(this ActiveTimer from, Old.ActiveTimer to)
    {
        to.Id = from.Id;
        to.HabitNodeId = from.HabitNodeId;
        to.StartedAtMs = from.StartedAtMs;
        to.TimerMode = from.TimerMode;
        to.SegmentIndex = from.SegmentIndex;
        to.PausedAtMs = from.PausedAtMs;
        to.AccumulatedPausedMs = from.AccumulatedPausedMs;
        to.CreatedAt = from.CreatedAt;
        to.UpdatedAt = from.UpdatedAt;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    public static ActiveTimer CopyTo(this Old.ActiveTimer from, ActiveTimer to)
    {
        to.Id = from.Id;
        to.HabitNodeId = from.HabitNodeId;
        to.StartedAtMs = from.StartedAtMs;
        to.TimerMode = from.TimerMode;
        to.SegmentIndex = from.SegmentIndex;
        to.PausedAtMs = from.PausedAtMs;
        to.AccumulatedPausedMs = from.AccumulatedPausedMs;
        to.CreatedAt = from.CreatedAt;
        to.UpdatedAt = from.UpdatedAt;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }
}
