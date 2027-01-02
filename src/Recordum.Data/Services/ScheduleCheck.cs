using Recordum.Core.Enums;
using Recordum.Core.Models;

namespace Recordum.Data.Services;

internal static class ScheduleCheck
{
    /// <summary>Un programma che non verrebbe mai non si salva; «solo storico» non ha frequenza, e una rimasta da prima mentirebbe nei dati.</summary>
    public static void Settle(HabitConfig c)
    {
        if (c.ScheduleType == ScheduleType.Free) (c.ScheduleDaysJson, c.ScheduleWeeklyTarget, c.ScheduleEveryXDays, c.ScheduleMonthlyDaysJson) = (null, null, null, null);
        if (c is { ScheduleType: ScheduleType.WeeklyX, ScheduleWeeklyTarget: null or <= 0 })
            throw new InvalidOperationException("ScheduleWeeklyTarget must be > 0 when ScheduleType is WeeklyX.");
        if (c is { ScheduleType: ScheduleType.EveryXDays, ScheduleEveryXDays: null or <= 0 })
            throw new InvalidOperationException("ScheduleEveryXDays must be > 0 when ScheduleType is EveryXDays.");
    }
}
