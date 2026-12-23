using System.Globalization;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.Formatting;

/// <summary>Parse/format di durate per la cella tempo (spec multivalue §4.1, scelta A: mask mm:ss).
/// Solo cifre = mm:ss compattato ("130" → 1:30). Format auto-scala: mm:ss → h:mm:ss → "Ng h:mm:ss" → "Na Ng".
/// Le lettere di giorni e anni seguono la lingua ("21g" / "21d"); gli esempi qui sotto sono in italiano.</summary>
public static class DurationFormat
{
    public static bool TryParse(string? text, out int seconds)
    {
        seconds = 0;
        var t = text?.Trim();
        if (string.IsNullOrEmpty(t)) return false;
        if (t.All(char.IsAsciiDigit))
        {
            // cifre nude: le ultime due sono i secondi ("130" → 1:30, "45" → 0:45)
            if (!int.TryParse(t.Length <= 2 ? t : t[^2..], NumberStyles.None, CultureInfo.InvariantCulture, out int ss)) return false;
            if (!int.TryParse(t.Length <= 2 ? "0" : t[..^2], NumberStyles.None, CultureInfo.InvariantCulture, out int mm)) return false;
            if (ss > 59) return false;
            long total = (long)mm * 60 + ss;
            if (total > int.MaxValue) return false;
            seconds = (int)total;
            return true;
        }
        var parts = t.Split(':');
        if (parts.Length is < 2 or > 3) return false;
        var nums = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out nums[i])) return false;
        if (parts.Length == 2)
        {
            if (nums[1] > 59) return false;
            long total = (long)nums[0] * 60 + nums[1];
            if (total > int.MaxValue) return false;
            seconds = (int)total;
        }
        else
        {
            if (nums[1] > 59 || nums[2] > 59) return false;
            long total = (long)nums[0] * 3600 + (long)nums[1] * 60 + nums[2];
            if (total > int.MaxValue) return false;
            seconds = (int)total;
        }
        return true;
    }

    public static string Format(int seconds)
    {
        if (seconds < 0) seconds = 0;
        const int Day = 86400, Year = 365 * Day;
        if (seconds >= Year) return FormatDays(seconds / Day);
        if (seconds >= Day)
        {
            int d = seconds / Day, rest = seconds % Day;
            return string.Create(CultureInfo.InvariantCulture,
                $"{d}{Strings.Duration_DayLetter} {rest / 3600}:{rest % 3600 / 60:00}:{rest % 60:00}");
        }
        if (seconds >= 3600)
            return string.Create(CultureInfo.InvariantCulture,
                $"{seconds / 3600}:{seconds % 3600 / 60:00}:{seconds % 60:00}");
        return string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:00}");
    }

    /// <summary>Una durata registrata, letta in parole come le cifre in testa (B7): "45 s", "20 min 30 s", "1 h 05 min"
    /// (da un'ora in su i secondi cadono), "1g 2h" dal giorno in su. L'orologio "20:00" si leggeva "alle venti".</summary>
    public static string FormatWords(int seconds)
    {
        if (seconds < 0) seconds = 0;
        if (seconds >= 86400) return FormatElapsed(TimeSpan.FromSeconds(seconds));
        int h = seconds / 3600, m = seconds % 3600 / 60, s = seconds % 60;
        var inv = CultureInfo.InvariantCulture;
        if (h > 0) return m > 0 ? string.Create(inv, $"{h} h {m:00} min") : string.Create(inv, $"{h} h");
        if (m > 0) return s > 0 ? string.Create(inv, $"{m} min {s} s") : string.Create(inv, $"{m} min");
        return string.Create(inv, $"{s} s");
    }

    /// <summary>"41g", "2a 41g" — usato anche dalla streak Resistance in formato tempo-trascorso.</summary>
    public static string FormatDays(int days)
    {
        if (days < 0) days = 0;
        return days < 365
            ? string.Create(CultureInfo.InvariantCulture, $"{days}{Strings.Duration_DayLetter}")
            : string.Create(CultureInfo.InvariantCulture, $"{days / 365}{Strings.Duration_YearLetter} {days % 365}{Strings.Duration_DayLetter}");
    }

    /// <summary>Elapsed-time display for the Resistance current streak: the two most significant
    /// units. "2a 41g" / "41g 6h" / "6h 12m" / "12m" / "appena ora". Years approximated as 365 days,
    /// consistent with <see cref="FormatDays"/>.</summary>
    public static string FormatElapsed(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        int totalDays = (int)elapsed.TotalDays;
        if (totalDays >= 365) return FormatDays(totalDays);
        if (totalDays >= 1)
            return string.Create(CultureInfo.InvariantCulture, $"{totalDays}{Strings.Duration_DayLetter} {elapsed.Hours}h");
        if (elapsed.TotalHours >= 1)
            return string.Create(CultureInfo.InvariantCulture, $"{elapsed.Hours}h {elapsed.Minutes}m");
        if (elapsed.TotalMinutes >= 1)
            return string.Create(CultureInfo.InvariantCulture, $"{elapsed.Minutes}m");
        return Strings.Duration_JustNow;
    }

    /// <summary>Live stopwatch format for the abstinence clock: seconds always visible.
    /// "21g 6:14:09" / "6:14:09" / "0:03:07". Days use the same "g" suffix as FormatDays.</summary>
    public static string FormatStopwatch(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        int days = (int)elapsed.TotalDays;
        int h = elapsed.Hours, m = elapsed.Minutes, s = elapsed.Seconds;
        return days >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{days}{Strings.Duration_DayLetter} {h}:{m:00}:{s:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{h}:{m:00}:{s:00}");
    }
}
