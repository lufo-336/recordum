using System.Globalization;

namespace Recordum.Presentation.Formatting;

/// <summary>Quantità e totali di tempo, scritti uguali nei documenti esportati e nei grafici.</summary>
public static class AmountText
{
    /// <summary>Un numero con le migliaia separate e al più <paramref name="decimals"/> decimali, senza zeri in coda.</summary>
    public static string Number(decimal n, int decimals = 4)
        => Math.Round(n, decimals, MidpointRounding.AwayFromZero).ToString("#,0.####", CultureInfo.CurrentCulture);

    /// <summary>Una durata in parole; oltre il giorno restano ore («230 h»): di un totale non si dicono i giorni.</summary>
    public static string Span(long seconds)
    {
        if (seconds < 86_400) return DurationFormat.FormatWords((int)Math.Max(0, seconds));
        var c = CultureInfo.CurrentCulture;
        long h = seconds / 3600, m = seconds % 3600 / 60;
        return m > 0 ? string.Create(c, $"{h:N0} h {m:00} min") : string.Create(c, $"{h:N0} h");
    }
}
