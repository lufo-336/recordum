using System.Globalization;
using System.Text.RegularExpressions;

namespace Recordum.Presentation.Formatting;

/// <summary>Il campo durata dei fogli sessione (TEL5-17). Un numero nudo sono minuti («45» = 45 min, «90» = 1 h 30); ore e
/// minuti con un separatore che la tastiera numerica del telefono ha («1.30», «1,30», «1 30») o con «:» dal computer
/// («1:30», «1:30:15»); dopo il separatore i minuti sono sempre due cifre («1.5» è ambiguo e si rifiuta). Il campo mostra
/// le parole di <see cref="DurationFormat.FormatWords"/> («30 min», «1 h 05 min», «14 s»), che si rileggono: un «0:14»
/// ora si leggerebbe 0 h 14 min. Diverso da <see cref="DurationFormat.TryParse"/>, che resta mm:ss per la cella tempo.</summary>
public static partial class SessionDurationText
{
    public static bool TryParse(string? text, out int seconds)
    {
        seconds = 0;
        var t = text?.Trim();
        if (string.IsNullOrEmpty(t)) return false;

        long total;
        if (BareMinutes().Match(t) is { Success: true } bare)
        {
            if (!TryNumber(bare.Groups[1].Value, out var m)) return false;
            total = m * 60;
        }
        else if (HoursMinutes().Match(t) is { Success: true } hm)
        {
            if (!TryNumber(hm.Groups["h"].Value, out var h) || !TryNumber(hm.Groups["m"].Value, out var m) || m > 59)
                return false;
            long s = 0;
            if (hm.Groups["s"].Success && (!TryNumber(hm.Groups["s"].Value, out s) || s > 59)) return false;
            total = h * 3600 + m * 60 + s;
        }
        else if (Words().Match(t) is { Success: true } w
                 && (w.Groups["d"].Success || w.Groups["h"].Success || w.Groups["m"].Success || w.Groups["s"].Success))
        {
            long d = 0, h = 0, m = 0, s = 0;
            if (w.Groups["d"].Success && !TryNumber(w.Groups["d"].Value, out d)) return false;
            if (w.Groups["h"].Success && !TryNumber(w.Groups["h"].Value, out h)) return false;
            if (w.Groups["m"].Success && !TryNumber(w.Groups["m"].Value, out m)) return false;
            if (w.Groups["s"].Success && !TryNumber(w.Groups["s"].Value, out s)) return false;
            total = d * 86400 + h * 3600 + m * 60 + s;
        }
        else
        {
            return false;
        }

        if (total > int.MaxValue) return false;
        seconds = (int)total;
        return true;
    }

    public static string Format(int seconds) => DurationFormat.FormatWords(seconds);

    // Al massimo 9 cifre per numero: niente overflow nei prodotti (999 999 999 × 86 400 sta in un long).
    private static bool TryNumber(string digits, out long value) =>
        long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    [GeneratedRegex(@"^([0-9]{1,9})$")]
    private static partial Regex BareMinutes();

    // «1.30», «1,30», «1 30», «1:30», «1:30:15», «1h30»
    [GeneratedRegex(@"^(?<h>[0-9]{1,9})(?:\s*[.,:]\s*|\s+|\s*h\s*)(?<m>[0-9]{2})(?::(?<s>[0-9]{2}))?$", RegexOptions.IgnoreCase)]
    private static partial Regex HoursMinutes();

    // «1g 2h» (in inglese «1d 2h»: valgono sempre tutt'e due), «1 h», «1 h 05 min», «20 min 30 s», «14 s»
    [GeneratedRegex(@"^(?:(?<d>[0-9]{1,9})\s*[gd]\s*)?(?:(?<h>[0-9]{1,9})\s*h\s*)?(?:(?<m>[0-9]{1,9})\s*min\s*)?(?:(?<s>[0-9]{1,9})\s*s)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Words();
}
