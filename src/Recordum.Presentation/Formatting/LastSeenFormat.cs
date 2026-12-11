using System.Globalization;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.Formatting;

/// <summary>Formatta «ultima volta» per la riga Home e i numeri in testa: oggi, ieri, N giorni fa (2–6), data corta (oltre 6), mai.</summary>
public static class LastSeenFormat
{
    public static string Format(DateOnly today, DateOnly? lastDay, CultureInfo? culture = null)
    {
        if (lastDay is not { } d) return Strings.Home_KeyFigure_LastSeen_Never;
        var diff = today.DayNumber - d.DayNumber;
        if (diff <= 0) return Strings.Home_KeyFigure_LastSeen_Today;
        if (diff == 1) return Strings.Home_KeyFigure_LastSeen_Yesterday;
        var c = culture ?? CultureInfo.CurrentCulture;
#pragma warning disable CA1863 // CompositeFormat caching non necessario per etichetta di bassa frequenza
        if (diff <= 6) return string.Format(c, Strings.Home_KeyFigure_LastSeen_DaysAgo, diff);
#pragma warning restore CA1863
        return d.ToString("d MMM", c);
    }
}
