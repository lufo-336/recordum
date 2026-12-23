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

    /// <summary>«N volte a settimana» detto a giorni, per chi ragiona a giorni (il giorno completo di un gruppo): quelli in cui è
    /// stata fatta e quelli in cui una volta è andata persa, perché la settimana non aveva più abbastanza giorni. Dipende solo da
    /// ciò che è già successo: un giorno chiuso non cambia più.</summary>
    /// <param name="start">Il primo giorno dell'abitudine: la settimana in cui nasce chiede solo la sua parte.</param>
    /// <param name="done">I giorni fatti dal lunedì della settimana di <paramref name="from"/>.</param>
    public static IEnumerable<DateOnly> WeeklyDays(int target, DateOnly start, DateOnly from, DateOnly to, IReadOnlySet<DateOnly> done)
    {
        ArgumentNullException.ThrowIfNull(done);
        for (var monday = MondayOf(from); monday <= to; monday = monday.AddDays(7))
        {
            var sunday = monday.AddDays(6);
            var first = monday < start ? start : monday;
            var missing = WeekShare(target, first);
            for (var d = first; d <= sunday && d <= to; d = d.AddDays(1))
            {
                if (!done.Contains(d) && missing <= sunday.DayNumber - d.DayNumber) continue;
                missing--;
                if (d >= from) yield return d;
            }
        }
    }

    /// <summary>Le settimane di «N volte a settimana» vanno dal lunedì alla domenica, qualunque sia la lingua.</summary>
    public static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>Quante volte la settimana chiede a chi comincia da <paramref name="first"/>: tutte da lunedì, la parte dei giorni che
    /// restano da un altro giorno (di domenica anche nessuna).</summary>
    public static int WeekShare(int target, DateOnly first)
    {
        var days = 7 - ((int)first.DayOfWeek + 6) % 7;
        return (int)Math.Round(target * days / 7.0, MidpointRounding.AwayFromZero);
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
                asked = times + Math.Max(0, WeekShare(target, first) - times - left);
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
