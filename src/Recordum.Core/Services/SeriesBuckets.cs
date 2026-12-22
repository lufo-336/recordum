namespace Recordum.Core.Services;

/// <summary>Un giorno con dei dati: quanti valori, la loro somma, il più alto e l'ultimo.</summary>
public readonly record struct SeriesDay(DateOnly Day, int Count, decimal Sum, decimal Highest, decimal Last);

/// <summary>Quanto tempo sta in una barra (o in un punto) di un grafico.</summary>
public enum SeriesSpan { Day, Week, Month }

/// <summary>Come i valori diventano uno solo, nel giorno e poi nella settimana o nel mese.</summary>
public enum SeriesRule
{
    /// <summary>Si sommano: chilometri, pagine, minuti.</summary>
    Sum,
    /// <summary>La media: il peso.</summary>
    Mean,
    /// <summary>Il più alto: il carico di un allenamento.</summary>
    Highest,
    /// <summary>L'ultimo del giorno, poi la media dei giorni: uno Stato.</summary>
    Last,
    /// <summary>Quanti giorni, qualunque cosa ci sia dentro.</summary>
    Days,
}

public readonly record struct SeriesBucket(DateOnly Start, decimal Value, int Days);

/// <summary>Raccoglie i giorni di una serie per giorno, settimana (dal lunedì) o mese. Dove non c'è niente non c'è un gruppo: un
/// giorno senza dati non è uno zero.</summary>
public static class SeriesBuckets
{
    public static IReadOnlyList<SeriesBucket> Of(IReadOnlyList<SeriesDay> days, SeriesSpan span, SeriesRule rule)
    {
        ArgumentNullException.ThrowIfNull(days);
        return days.GroupBy(d => StartOf(d.Day, span)).OrderBy(g => g.Key).Select(g =>
        {
            var values = g.Select(d => ValueOf(d, rule)).ToList();
            var value = rule switch
            {
                SeriesRule.Sum or SeriesRule.Days => values.Sum(),
                SeriesRule.Highest => values.Max(),
                _ => values.Average(),
            };
            return new SeriesBucket(g.Key, value, values.Count);
        }).ToList();
    }

    public static decimal ValueOf(SeriesDay day, SeriesRule rule) => rule switch
    {
        SeriesRule.Sum => day.Sum,
        SeriesRule.Mean => day.Count == 0 ? 0 : day.Sum / day.Count,
        SeriesRule.Highest => day.Highest,
        SeriesRule.Last => day.Last,
        _ => 1,
    };

    public static DateOnly StartOf(DateOnly day, SeriesSpan span) => span switch
    {
        SeriesSpan.Week => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
        SeriesSpan.Month => new DateOnly(day.Year, day.Month, 1),
        _ => day,
    };

    public static DateOnly EndOf(DateOnly start, SeriesSpan span) => span switch
    {
        SeriesSpan.Week => start.AddDays(6),
        SeriesSpan.Month => start.AddMonths(1).AddDays(-1),
        _ => start,
    };
}
