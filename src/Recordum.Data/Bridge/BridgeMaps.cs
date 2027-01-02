using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Bridge;

/// <summary>Le copie fra le righe del database e le forme che le schermate di oggi conoscono, nei due versi. Una proprietà senza la sua copia la trova
/// <c>BridgeMapsTests</c>, per riflessione. I valori di una registrazione non sono una copia: li traduce <see cref="CompletionBridge"/>.</summary>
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
        to.Repeatable = from.Repeatable;
        to.SeriesLabelsJson = from.SeriesLabelsJson;
        to.UpdatedAtMs = from.UpdatedAtMs;
        return to;
    }

    public static Completion ToRow(this Old.Completion old) => CopyTo(old, new Completion());

    public static Old.Completion CopyTo(this Completion from, Old.Completion to)
    {
        to.Id = from.Id;
        to.HabitNodeId = from.HabitNodeId;
        to.CompletedAt = from.CompletedAt;
        to.CompletedAtMs = from.CompletedAtMs;
        to.Label = from.Label;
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
        to.Label = from.Label;
        to.Notes = from.Notes;
        to.LastEditedDeviceName = from.LastEditedDeviceName;
        to.IsRetroactive = from.IsRetroactive;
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
