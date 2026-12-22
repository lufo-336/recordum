using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;

namespace Recordum.Core.Services;

/// <summary>Quanti giorni il programma chiedeva in una finestra e quanti ne sono stati fatti. «Tre volte a settimana» non
/// chiede tutti i giorni: ne chiede tre per settimana, e farne quattro non ripaga la settimana dopo. La giornata aperta
/// non pesa finché non è fatta.</summary>
public static class ScheduleAdherence
{
    /// <summary>Null senza programma: non c'è niente con cui confrontare.</summary>
    /// <param name="done">I giorni con una registrazione.</param>
    public static (int Expected, int Done)? Between(
        IScheduleEvaluator scheduler, ScheduledRules rules, DateOnly from, DateOnly to, IReadOnlySet<DateOnly> done, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(done);
        if (rules.Type == ScheduleType.Free) return null;
        if (to > today) to = today;
        if (from < rules.HabitCreatedDate) from = rules.HabitCreatedDate;
        if (from > to) return (0, 0);
        return rules is { Type: ScheduleType.WeeklyX, WeeklyTarget: > 0 and < 7 }
            ? ByWeek(rules.WeeklyTarget.Value, from, to, done, today)
            : ByDay(scheduler, rules, from, to, done, today);
    }

    private static (int, int) ByDay(
        IScheduleEvaluator scheduler, ScheduledRules rules, DateOnly from, DateOnly to, IReadOnlySet<DateOnly> done, DateOnly today)
    {
        int expected = 0, hit = 0;
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            if (!scheduler.IsScheduled(d, rules)) continue;
            if (done.Contains(d)) hit++;
            else if (d == today) continue;
            expected++;
        }
        return (expected, hit);
    }

    private static (int, int) ByWeek(int target, DateOnly from, DateOnly to, IReadOnlySet<DateOnly> done, DateOnly today)
    {
        int expected = 0, hit = 0;
        for (var first = from; first <= to;)
        {
            var sunday = first.AddDays((7 - (int)first.DayOfWeek) % 7);
            var last = sunday < to ? sunday : to;
            var times = 0;
            for (var d = first; d <= last; d = d.AddDays(1))
                if (done.Contains(d)) times++;
            times = Math.Min(times, target);

            int asked;
            if (last == today)
            {
                // La settimana in corso: è perso solo ciò che non ci sta più nei giorni che restano.
                var left = sunday.DayNumber - today.DayNumber + (done.Contains(today) ? 0 : 1);
                asked = times + Math.Max(0, target - times - left);
            }
            else
            {
                var days = last.DayNumber - first.DayNumber + 1;
                asked = Math.Max(times, (int)Math.Round(target * days / 7.0, MidpointRounding.AwayFromZero));
            }
            expected += asked;
            hit += times;
            first = last.AddDays(1);
        }
        return (expected, hit);
    }
}
