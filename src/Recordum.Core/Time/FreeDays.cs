using Recordum.Core.Models;

namespace Recordum.Core.Time;

/// <summary>I giorni liberi di un'astinenza: quelli dentro un periodo, tranne quello in cui è finito.</summary>
public static class FreeDays
{
    /// <param name="to">L'ultimo giorno della finestra: chi chiama non va oltre oggi.</param>
    public static HashSet<DateOnly> Between(IEnumerable<AbstinencePeriod> periods, DayBoundary day, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(periods);
        ArgumentNullException.ThrowIfNull(day);
        var free = new HashSet<DateOnly>();
        var lapses = new List<DateOnly>();
        foreach (var p in periods)
        {
            if (p.EndedAtMs == p.StartedAtMs) continue;   // durata zero = riparazione dell'unione, non un periodo vissuto
            var first = day.DayOf(p.StartedAtMs);
            var last = to;
            if (p.EndedAtMs is { } end)
            {
                lapses.Add(day.DayOf(end));
                last = lapses[^1].AddDays(-1);
            }
            for (var d = first < from ? from : first; d <= last && d <= to; d = d.AddDays(1)) free.Add(d);
        }
        // Una ricaduta e una ripresa nello stesso giorno: il giorno della ricaduta resta non libero.
        free.ExceptWith(lapses);
        return free;
    }
}
