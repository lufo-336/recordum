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

    /// <summary>«3 dicembre», «December 3».</summary>
    public static string MonthDay(DateOnly day) => day.ToString("M", CultureInfo.CurrentCulture);

    /// <summary>«3 dic», «Dec 3».</summary>
    public static string Short(DateOnly day)
        => day.ToString(Brief(CultureInfo.CurrentCulture.DateTimeFormat.MonthDayPattern), CultureInfo.CurrentCulture);

    /// <summary>«3 dic 14:05», «3 dic 2026 14:05»: quando è successo sull'orologio di chi legge, che non è il giorno a cui una cosa
    /// appartiene.</summary>
    public static string Moment(DateTime local, bool withYear = false)
        => $"{local.ToString(withYear ? WithYear : Brief(CultureInfo.CurrentCulture.DateTimeFormat.MonthDayPattern), CultureInfo.CurrentCulture)} {Time(local)}";

    /// <summary>«gio 3 dic», «Thu, Dec 3».</summary>
    public static string Weekday(DateOnly day)
        => day.ToString(Brief(Year().Replace(CultureInfo.CurrentCulture.DateTimeFormat.LongDatePattern, "").Trim(' ', ',')), CultureInfo.CurrentCulture);

    /// <summary>«3 dic 2026», «Dec 3, 2026».</summary>
    public static string ShortYear(DateOnly day) => Range(day, day);

    /// <summary>«14:05», «2:05 PM».</summary>
    public static string Time(DateTime local) => local.ToString("t", CultureInfo.CurrentCulture);

    public static string Time(TimeOnly local) => local.ToString("t", CultureInfo.CurrentCulture);

    private static bool MonthFirst => CultureInfo.CurrentCulture.DateTimeFormat.MonthDayPattern.TrimStart().StartsWith('M');

    private static string WithYear => MonthFirst ? "MMM d, yyyy" : "d MMM yyyy";

    private static string Brief(string pattern)
        => pattern.Replace("dddd", "ddd", StringComparison.Ordinal).Replace("MMMM", "MMM", StringComparison.Ordinal);

    /// <summary>«dicembre 2026».</summary>
    public static string Month(DateOnly day) => day.ToString("MMMM yyyy", CultureInfo.CurrentCulture);

    /// <summary>«7–13 dic 2026», «30 nov – 6 dic 2026», «Dec 7–13, 2026»: ciò che i due capi hanno in comune si dice una volta.</summary>
    public static string Range(DateOnly first, DateOnly last)
    {
        var c = CultureInfo.CurrentCulture;
        var monthFirst = MonthFirst;
        string Short(DateOnly d) => d.ToString(monthFirst ? "MMM d" : "d MMM", c);
        string Full(DateOnly d) => d.ToString(WithYear, c);
        if (first == last) return Full(last);
        if (first.Year != last.Year) return $"{Full(first)} – {Full(last)}";
        if (first.Month != last.Month) return $"{Short(first)} – {Full(last)}";
        return monthFirst ? $"{Short(first)}–{last.Day.ToString(c)}, {last.Year.ToString(c)}" : $"{first.Day.ToString(c)}–{Full(last)}";
    }

    /// <summary>L'anno nel formato lungo, con i segni che lo legano al resto: «, yyyy», « 'de' yyyy».</summary>
    [GeneratedRegex(@"(?:[\s,]|'[^']*')*y+(?:'[^']*'|[\s,.])*")]
    private static partial Regex Year();
}
