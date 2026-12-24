using System.Globalization;
using Recordum.Core.Abstractions;
using Recordum.Core.Models;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;

namespace Recordum.UI.Phone;

/// <summary>Ciò che dice la notifica di un timer che corre (spec 2026-11-24, §10.4).</summary>
/// <param name="RunsFromMs">Da quando Android conta, in millisecondi Unix: l'inizio più le pause già fatte, così il cronometro segna il tempo
/// netto senza che l'app resti sveglia. Null in pausa: continuerebbe a contare da fermo.</param>
public sealed record TimerNotification(Guid HabitNodeId, string Title, string Text, long? RunsFromMs, string ColorHex)
{
    private const string LinkPrefix = "recordum://timer/";

    public static TimerNotification Of(ActiveTimer timer, string habitName, string colorHex, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(timer);
        ArgumentNullException.ThrowIfNull(clock);

        string pattern, value;
        if (timer.PausedAtMs is { } pausedAt)
        {
            pattern = Strings.Phone_Timer_Notification_Paused;
            value = DurationFormat.Format((int)((pausedAt - timer.StartedAtMs - timer.AccumulatedPausedMs) / 1000));   // mai sotto lo zero
        }
        else
        {
            pattern = Strings.Phone_Timer_Notification_Since;
            value = DayText.Time(TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(timer.StartedAtMs), clock.LocalTimeZone).DateTime);
        }
#pragma warning disable CA1863 // la lingua dell'app può cambiare nei test
        var text = string.Format(CultureInfo.CurrentCulture, pattern, value);
#pragma warning restore CA1863
        long? runsFrom = timer.PausedAtMs is null ? timer.StartedAtMs + timer.AccumulatedPausedMs : null;
        return new TimerNotification(timer.HabitNodeId, habitName, text, runsFrom, colorHex);
    }

    /// <summary>L'indirizzo che la notifica porta con sé: al tocco dice quale abitudine aprire.</summary>
    public static string LinkTo(Guid habitNodeId) => LinkPrefix + habitNodeId.ToString("D");

    public static Guid? HabitIn(string? link) =>
        link is not null
        && link.StartsWith(LinkPrefix, StringComparison.OrdinalIgnoreCase)
        && Guid.TryParseExact(link.AsSpan(LinkPrefix.Length), "D", out var habit)
            ? habit
            : null;
}
