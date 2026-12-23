using System.Globalization;

namespace Recordum.Presentation.Formatting;

/// <summary>Quantità e totali di tempo, scritti uguali nei documenti esportati e nei grafici.</summary>
public static class AmountText
{
    /// <summary>Un numero con le migliaia separate e al più <paramref name="decimals"/> decimali, senza zeri in coda.</summary>
    public static string Number(decimal n, int decimals = 4)
        => Math.Round(n, decimals, MidpointRounding.AwayFromZero).ToString("#,0.####", CultureInfo.CurrentCulture);

    /// <summary>«1 volta», «3 volte»: <paramref name="one"/> è già scritto, <paramref name="many"/> aspetta il numero.</summary>
    public static string Count(decimal n, string one, string many)
        => n == 1 ? one : string.Format(CultureInfo.CurrentCulture, many, Number(n, 1));

    /// <summary>Che parte è, da 0 a 1: «40%». Una parte piccolissima resta «&lt;1%» e quasi tutto «&gt;99%»: 0 e 100 sono niente e tutto.</summary>
    public static string Percent(double part)
    {
        var whole = Math.Round(part * 100, MidpointRounding.AwayFromZero);
        return part > 0 && whole < 1 ? "<1%" : part < 1 && whole > 99 ? ">99%" : string.Create(CultureInfo.CurrentCulture, $"{whole:0}%");
    }

    /// <summary>Una durata in parole; oltre il giorno restano ore («230 h»): di un totale non si dicono i giorni.</summary>
    public static string Span(long seconds)
    {
        if (seconds < 86_400) return DurationFormat.FormatWords((int)Math.Max(0, seconds));
        var c = CultureInfo.CurrentCulture;
        long h = seconds / 3600, m = seconds % 3600 / 60;
        return m > 0 ? string.Create(c, $"{h:N0} h {m:00} min") : string.Create(c, $"{h:N0} h");
    }
}
