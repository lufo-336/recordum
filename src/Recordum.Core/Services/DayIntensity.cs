using Recordum.Core.Enums;

namespace Recordum.Core.Services;

/// <summary>Quanto è pieno un giorno registrato su una mappa: da 1 (appena) a 4 (pieno). Una regola sola per il
/// calendario, la mappa dell'anno e i documenti esportati; un giorno senza registrazioni non passa di qui.</summary>
public static class DayIntensity
{
    /// <param name="max">Il giorno più alto fra quelli mostrati insieme.</param>
    /// <param name="scaleFraction">Per uno Stato con una scala: dove cade il valore, 0–1. Il massimo del periodo non c'entra.</param>
    public static int Step(HabitType type, decimal value, decimal max, decimal? scaleFraction = null)
    {
        if (type is HabitType.Action or HabitType.Journal or HabitType.Resistance) return 4;   // fatto = pieno
        if (scaleFraction is { } f) return Clamp(f);
        return max <= 0 || value <= 0 ? 1 : Clamp(value / max);
    }

    // Zero è pur sempre una registrazione ("nessun dolore"): il gradino più basso, mai vuoto.
    private static int Clamp(decimal fraction) => Math.Clamp((int)Math.Ceiling(fraction * 4), 1, 4);
}
