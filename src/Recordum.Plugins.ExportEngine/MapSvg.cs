using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Recordum.Plugins.Contracts.Export;

namespace Recordum.Plugins.ExportEngine;

/// <summary>La mappa dei giorni come disegno, uguale in HTML e PDF: il colore dell'abitudine ai quattro gradini della
/// mappa dell'app, i mesi sopra le colonne, la legenda sotto.</summary>
internal static partial class MapSvg
{
    private const int Cell = 11, Step = 14, Top = 16, LegendTop = Top + 7 * Step + 6;
    private const int LegendWidth = 150;

    /// <summary>Una mappa senza parole di legenda («fatto» non ha gradini) finisce coi quadratini.</summary>
    private static bool HasLegend(ExportMap map) => map.Less.Length > 0 || map.More.Length > 0;

    /// <summary>Gli stessi gradini di <c>Opacity.Heat1…4</c> dell'app.</summary>
    private static readonly string[] s_opacity = ["0.25", "0.5", "0.75", "1"];

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex Rgb();

    /// <summary>Un colore scritto dall'utente o arrivato da un altro dispositivo: solo «#RRGGBB», o il grigio.</summary>
    public static string Color(string hex) => Rgb().IsMatch(hex) ? hex : hex.Length == 9 && Rgb().IsMatch("#" + hex[3..]) ? "#" + hex[3..] : "#808080";

    public static int Width(ExportMap map) => Math.Max(map.Weeks * Step - (Step - Cell), HasLegend(map) ? LegendWidth : 0);

    /// <param name="ink">Il colore delle scritte ("currentColor" in una pagina, un colore vero in un PDF).</param>
    /// <param name="font">La famiglia delle scritte.</param>
    public static string Draw(ExportMap map, string colorHex, string ink, string font)
    {
        var sb = new StringBuilder();
        var legend = HasLegend(map);
        int w = Width(map), height = legend ? LegendTop + Cell + 1 : Top + 7 * Step - (Step - Cell);
        sb.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {w} {height}\" width=\"{w}\" height=\"{height}\" role=\"img\" aria-label=\"{E(map.Caption)}\">");
        sb.Append(CultureInfo.InvariantCulture, $"<g fill=\"{ink}\" font-family=\"{font}\" font-size=\"10\">");
        foreach (var month in map.Months) sb.Append(CultureInfo.InvariantCulture, $"<text x=\"{month.Week * Step}\" y=\"10\">{E(month.Name)}</text>");
        var x = w - LegendWidth;
        if (legend)
        {
            sb.Append(CultureInfo.InvariantCulture, $"<text x=\"{x + 34}\" y=\"{LegendTop + 9}\" text-anchor=\"end\">{E(map.Less)}</text>");
            sb.Append(CultureInfo.InvariantCulture, $"<text x=\"{x + 40 + 5 * Step + 2}\" y=\"{LegendTop + 9}\">{E(map.More)}</text>");
        }
        sb.Append("</g>");

        var days = map.Cells.ToLookup(c => Math.Clamp(c.Step, 1, 4), c => c.Week * 7 + c.Weekday);
        var filled = map.Cells.Select(c => c.Week * 7 + c.Weekday).ToHashSet();
        Group("#808080", "0.16", Enumerable.Range(map.FirstDay, Math.Max(0, map.LastDay - map.FirstDay + 1)).Where(d => !filled.Contains(d)), 0);
        for (var step = 1; step <= 4; step++) Group(Color(colorHex), s_opacity[step - 1], days[step], step);
        return sb.Append("</svg>").ToString();

        void Group(string fill, string opacity, IEnumerable<int> at, int place)
        {
            sb.Append(CultureInfo.InvariantCulture, $"<g fill=\"{fill}\" fill-opacity=\"{opacity}\">");
            foreach (var d in at) Square(d / 7 * Step, Top + d % 7 * Step);
            if (legend) Square(x + 40 + place * Step, LegendTop);
            sb.Append("</g>");
        }

        void Square(int left, int top)
            => sb.Append(CultureInfo.InvariantCulture, $"<rect x=\"{left}\" y=\"{top}\" width=\"{Cell}\" height=\"{Cell}\" rx=\"2\"/>");
    }

    /// <summary>Testo dentro un documento a marcatori: le lettere restano lettere, i segni non lo diventano.</summary>
    public static string E(string s) => s.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);
}
