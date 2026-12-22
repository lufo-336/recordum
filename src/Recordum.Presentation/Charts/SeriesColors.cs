using System.Globalization;

namespace Recordum.Presentation.Charts;

/// <summary>Due serie dello stesso colore nello stesso riquadro non si distinguono: la seconda prende una sfumatura del suo.</summary>
internal static class SeriesColors
{
    // Com'è, più chiaro, più scuro, molto più chiaro, molto più scuro: si vedono su un tema e sull'altro.
    private static readonly double[] Shifts = [0, 0.45, -0.35, 0.68, -0.6];

    /// <summary>Il colore da usare, aggiunto a quelli presi.</summary>
    public static string Apart(string hex, List<string> taken)
    {
        var free = Shifts.Select(s => Shift(hex, s)).FirstOrDefault(c => !taken.Contains(c, StringComparer.OrdinalIgnoreCase)) ?? hex;
        taken.Add(free);
        return free;
    }

    private static string Shift(string hex, double by)
    {
        if (by == 0 || hex.Length != 7 || !int.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)) return hex;
        int One(int c) => (int)Math.Round(by > 0 ? c + (255 - c) * by : c * (1 + by));
        return string.Create(CultureInfo.InvariantCulture, $"#{One(rgb >> 16):X2}{One((rgb >> 8) & 255):X2}{One(rgb & 255):X2}");
    }
}
