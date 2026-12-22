using System.Globalization;

namespace Recordum.Presentation.Formatting;

/// <summary>Un'ora scritta a mano, capita allo stesso modo in ogni casella: «5:00», «05.00» (in Italia si scrive anche col punto)
/// e la sola ora intera, che è la scorciatoia più comune.</summary>
public static class HourText
{
    private static readonly string[] Formats = ["H:mm", "HH:mm", "H.mm", "HH.mm", "%H", "HH"];

    public static bool TryParse(string? text, out TimeOnly time)
        => TimeOnly.TryParseExact(text?.Trim(), Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    /// <summary>La forma che si salva e che si rilegge nella casella: «05:00».</summary>
    public static string Full(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);
}
