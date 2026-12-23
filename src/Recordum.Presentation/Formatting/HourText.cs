#pragma warning disable CA1863 // la lingua dell'app può cambiare nei test
using System.Globalization;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.Formatting;

/// <summary>Un'ora scritta a mano, capita allo stesso modo in ogni casella: «5:00», «05.00» (in Italia si scrive anche col punto),
/// «5:30 PM» e la sola ora intera, che è la scorciatoia più comune.</summary>
public static class HourText
{
    private static readonly string[] Formats =
        ["H:mm", "HH:mm", "H.mm", "HH.mm", "%H", "HH", "h:mm tt", "h:mmtt", "h.mm tt", "h.mmtt", "h tt", "htt"];

    public static bool TryParse(string? text, out TimeOnly time)
    {
        var typed = text?.Trim() ?? string.Empty;
        // Prima di «PM» il sistema mette uno spazio che nessuna tastiera scrive (U+202F).
        return TimeOnly.TryParseExact(typed.Replace('\u202f', ' ').Replace('\u00a0', ' '), Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time)
            || TimeOnly.TryParseExact(typed, "t", CultureInfo.CurrentCulture, DateTimeStyles.None, out time);
    }

    /// <summary>L'ora capita, come si rilegge nella casella e nel resto dell'app: «05:00», «5:00 AM».</summary>
    public static string Shown(TimeOnly time) => DayText.Time(time);

    /// <summary>La forma che si salva, uguale in ogni paese: «05:00».</summary>
    public static string Saved(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Che cosa scrivere quando l'ora non si capisce, con un esempio scritto come lo scrive chi legge.</summary>
    public static string NotUnderstood =>
        string.Format(CultureInfo.CurrentCulture, Strings.Settings_General_DailyResetTime_Error, Shown(new TimeOnly(4, 30)));
}
