#pragma warning disable CA1720 // Long: come ScaleText.Long, la forma per esteso
using System.Globalization;
using System.Text.RegularExpressions;

namespace Recordum.Presentation.Formatting;

/// <summary>Le date come si scrivono nel paese di chi legge: ordine di giorno e mese e segni vengono dalla cultura corrente.</summary>
public static partial class DayText
{
    /// <summary>Il giorno per esteso; l'anno solo quando non è quello di <paramref name="today"/>: «giovedì 3 dicembre».</summary>
    public static string Long(DateOnly day, DateOnly today)
        => day.Year == today.Year ? Long(day) : day.ToString("D", CultureInfo.CurrentCulture);

    /// <summary>Il giorno per esteso, senza l'anno.</summary>
    public static string Long(DateOnly day)
        => day.ToString(Year().Replace(CultureInfo.CurrentCulture.DateTimeFormat.LongDatePattern, "").Trim(' ', ','), CultureInfo.CurrentCulture);

    /// <summary>«dicembre 2026».</summary>
    public static string Month(DateOnly day) => day.ToString("MMMM yyyy", CultureInfo.CurrentCulture);

    /// <summary>«7–13 dic 2026», «30 nov – 6 dic 2026», «Dec 7–13, 2026»: ciò che i due capi hanno in comune si dice una volta.</summary>
    public static string Range(DateOnly first, DateOnly last)
    {
        var c = CultureInfo.CurrentCulture;
        var monthFirst = c.DateTimeFormat.MonthDayPattern.TrimStart().StartsWith('M');
        string Short(DateOnly d) => d.ToString(monthFirst ? "MMM d" : "d MMM", c);
        string Full(DateOnly d) => d.ToString(monthFirst ? "MMM d, yyyy" : "d MMM yyyy", c);
        if (first == last) return Full(last);
        if (first.Year != last.Year) return $"{Full(first)} – {Full(last)}";
        if (first.Month != last.Month) return $"{Short(first)} – {Full(last)}";
        return monthFirst ? $"{Short(first)}–{last.Day.ToString(c)}, {last.Year.ToString(c)}" : $"{first.Day.ToString(c)}–{Full(last)}";
    }

    /// <summary>L'anno nel formato lungo, con i segni che lo legano al resto: «, yyyy», « 'de' yyyy».</summary>
    [GeneratedRegex(@"(?:[\s,]|'[^']*')*y+(?:'[^']*'|[\s,.])*")]
    private static partial Regex Year();
}
