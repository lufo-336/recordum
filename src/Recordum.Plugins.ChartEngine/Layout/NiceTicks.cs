using System.Globalization;
using Recordum.Plugins.Contracts.Charts;

namespace Recordum.Plugins.ChartEngine.Layout;

/// <summary>Le tacche di un asse: passi tondi, mai più di quanti ne chiede chi disegna, sempre da sotto il minimo a sopra
/// il massimo.</summary>
public static class NiceTicks
{
    private const double GapBetweenNames = 8;

    /// <summary>Da quanti giorni in su una barra è un mese.</summary>
    internal const double MonthStep = 28;

    /// <param name="most">Quanti intervalli al massimo (almeno due: a cavallo dello zero ne servono due).</param>
    /// <param name="whole">Valori che si contano: il passo non scende sotto uno.</param>
    public static IReadOnlyList<double> Numbers(double min, double max, int most, bool whole = false)
    {
        (min, max) = Open(min, max, whole ? 1 : Math.Abs(max) * 0.05);
        var exponent = whole ? 0 : (int)Math.Floor(Math.Log10((max - min) / Math.Max(2, most))) - 1;
        for (; ; exponent++)
            foreach (var digit in (ReadOnlySpan<int>)[1, 2, 5])
                if (Along(min, max, digit * Math.Pow(10, exponent), most) is { } steps)
                    // La divisione, e non il prodotto, dà 0,3 e non 0,30000000000000004.
                    return [.. steps.Select(i => exponent < 0 ? i * digit / Math.Pow(10, -exponent) : i * digit * Math.Pow(10, exponent))];
    }

    private static readonly double[] TimeSteps =
        [1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600, 2 * 3600, 3 * 3600, 5 * 3600];

    /// <summary>Come <see cref="Numbers"/>, ma i passi sono quelli dell'orologio.</summary>
    public static IReadOnlyList<double> Durations(double min, double max, int most)
    {
        (min, max) = Open(min, max, 60);
        foreach (var step in TimeSteps)
            if (Along(min, max, step, most) is { } steps) return [.. steps.Select(i => i * step)];
        return [.. Numbers(min / 3600, max / 3600, most, whole: true).Select(h => h * 3600)];
    }

    private static (double, double) Open(double min, double max, double room)
    {
        if (min != max) return (min, max);
        if (min == 0) return (0, 1);
        return min > 0 ? (Math.Max(0, min - room), max + room) : (min - room, Math.Min(0, max + room));
    }

    private static IEnumerable<double>? Along(double min, double max, double step, int most)
    {
        const double rounding = 1e-9;
        double first = Math.Floor(min / step + rounding), last = Math.Ceiling(max / step - rounding);
        if (last - first > Math.Max(2, most)) return null;
        return Enumerable.Range(0, (int)(last - first) + 1).Select(i => first + i);
    }

    public static string NumberText(double value, CultureInfo? culture = null) => value.ToString("#,0.####", culture ?? CultureInfo.CurrentCulture);

    /// <summary>«0», «45 s», «30 min», «1 h 30 min», «20 h».</summary>
    public static string DurationText(double seconds)
    {
        var total = (long)Math.Round(seconds);
        if (total == 0) return "0";
        var sign = total < 0 ? "−" : "";
        total = Math.Abs(total);
        long h = total / 3600, m = total % 3600 / 60, s = total % 60;
        var parts = new List<string>(3);
        if (h > 0) parts.Add(h.ToString("N0", CultureInfo.CurrentCulture) + " h");
        if (m > 0) parts.Add(string.Create(CultureInfo.InvariantCulture, $"{m} min"));
        if (s > 0) parts.Add(string.Create(CultureInfo.InvariantCulture, $"{s} s"));
        return sign + string.Join(' ', parts);
    }

    /// <summary>I giorni che si scrivono sotto un asse del tempo: tutti, i lunedì, i primi del mese o dell'anno, il più fitto
    /// che ci sta senza che due nomi si tocchino. Gennaio porta l'anno.</summary>
    /// <param name="every">I giorni di una barra: sotto quella di una settimana non si scrivono i giorni, sotto quella di un mese
    /// nemmeno i lunedì.</param>
    public static IReadOnlyList<ChartTick> Days(DateOnly from, DateOnly to, double room, Func<string, double> width, CultureInfo? culture = null, double every = 1)
    {
        ArgumentNullException.ThrowIfNull(width);
        culture ??= CultureInfo.CurrentCulture;
        if (from > to) return [];
        var perDay = room / (to.DayNumber - from.DayNumber + 1);
        foreach (var days in Rhythms(from, to, every))
        {
            var ticks = days.Select(d => new ChartTick(d.Day.DayNumber, Name(d.Day, d.Kind, culture))).ToList();
            if (ticks.Count > 0 && Fits(ticks)) return ticks;
        }
        return [new ChartTick(to.DayNumber, Name(to, Kind.Day, culture))];

        bool Fits(List<ChartTick> ticks)
        {
            for (var i = 1; i < ticks.Count; i++)
                if ((ticks[i].At - ticks[i - 1].At) * perDay < (width(ticks[i].Text) + width(ticks[i - 1].Text)) / 2 + GapBetweenNames) return false;
            return true;
        }
    }

    private enum Kind { Day, Month, Year }

    private static IEnumerable<IEnumerable<(DateOnly Day, Kind Kind)>> Rhythms(DateOnly from, DateOnly to, double every)
    {
        var span = to.DayNumber - from.DayNumber + 1;
        foreach (var step in (int[])[1, 2])
            if (span <= 62 && every < 7) yield return Every(from, to, step, Kind.Day);
        var monday = from.AddDays((8 - (int)from.DayOfWeek) % 7);
        foreach (var weeks in (int[])[1, 2])
            if (span <= 400 && every < MonthStep) yield return Every(monday, to, 7 * weeks, Kind.Day);
        foreach (var months in (int[])[1, 2, 3, 6])
            yield return Firsts(from, to).Where(d => (d.Month - 1) % months == 0).Select(d => (d, Kind.Month));
        foreach (var years in (int[])[1, 2, 5, 10, 20])
            yield return Firsts(from, to).Where(d => d.Month == 1 && d.Year % years == 0).Select(d => (d, Kind.Year));
    }

    private static IEnumerable<(DateOnly, Kind)> Every(DateOnly first, DateOnly to, int step, Kind kind)
    {
        for (var d = first; d <= to; d = d.AddDays(step)) yield return (d, kind);
    }

    private static IEnumerable<DateOnly> Firsts(DateOnly from, DateOnly to)
    {
        var d = new DateOnly(from.Year, from.Month, 1);
        if (d < from) d = d.AddMonths(1);
        for (; d <= to; d = d.AddMonths(1)) yield return d;
    }

    private static string Name(DateOnly day, Kind kind, CultureInfo culture) => kind switch
    {
        Kind.Year => day.Year.ToString(CultureInfo.InvariantCulture),
        Kind.Month => day.Month == 1 ? day.Year.ToString(CultureInfo.InvariantCulture) : Month(day, culture),
        // L'ordine di giorno e mese è quello del paese: «7 dic», «Dec 7».
        _ => culture.DateTimeFormat.MonthDayPattern.TrimStart().StartsWith('M')
            ? $"{Month(day, culture)} {day.Day}" : $"{day.Day} {Month(day, culture)}",
    };

    private static string Month(DateOnly day, CultureInfo culture) => culture.DateTimeFormat.GetAbbreviatedMonthName(day.Month).TrimEnd('.');
}
