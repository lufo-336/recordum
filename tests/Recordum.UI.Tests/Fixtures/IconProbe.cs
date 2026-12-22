using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Path = Avalonia.Controls.Shapes.Path;

namespace Recordum.UI.Tests.Fixtures;

/// <summary>Un'icona più larga che alta (una freccina, una spunta) in un riquadro quadrato si disegna in alto a sinistra: Avalonia
/// scala la geometria ma non la centra, e l'icona sembra fuori riga. Con <c>MaxWidth</c>/<c>MaxHeight</c> al posto delle misure fisse il
/// riquadro segue il disegno e la disposizione lo centra. Elenca quelle fuori centro da vedersi.</summary>
internal static class IconProbe
{
    public static List<string> OffCentre(Visual root) =>
        [.. root.GetVisualDescendants().OfType<Path>()
            .Where(p => p.IsEffectivelyVisible && p.Stretch == Stretch.Uniform && p.RenderedGeometry is not null && p.Bounds is { Width: > 0, Height: > 0 })
            .Select(p => (Path: p, Off: p.RenderedGeometry!.Bounds.Center - new Point(p.Bounds.Width / 2, p.Bounds.Height / 2)))
            .Where(x => Math.Abs(x.Off.X) > 2 || Math.Abs(x.Off.Y) > 1.5)
            .Select(x => $"{x.Path.Name ?? "Path"}[{string.Join('.', x.Path.Classes)}] in {Owner(x.Path)}: {x.Off.X:0.#};{x.Off.Y:0.#}")
            .Distinct()];

    /// <summary>Un'icona dentro una casella di testo che ne tocca il bordo: il margine interno della casella vale solo per il testo.</summary>
    public static List<string> OnTheEdge(Visual root) =>
        [.. root.GetVisualDescendants().OfType<Path>()
            .Where(p => p.IsEffectivelyVisible && p.Bounds is { Width: > 0, Height: > 0 })
            .Select(p => (Path: p, Box: p.FindAncestorOfType<TextBox>()))
            .Where(x => x.Box is not null && x.Path.FindAncestorOfType<Button>() is null)
            .Select(x => (x.Path, x.Box, At: x.Path.TranslatePoint(default, x.Box!)!.Value.X))
            .Where(x => x.At < 6 || x.At + x.Path.Bounds.Width > x.Box!.Bounds.Width - 6)
            .Select(x => $"{x.Path.Name ?? "Path"} in {x.Box!.Name}: a {x.At:0.#} dal bordo")
            .Distinct()];

    private static string Owner(Visual p) => string.Join(" < ", p.GetVisualAncestors().OfType<Control>()
        .Where(c => c is UserControl or Window || !string.IsNullOrEmpty(c.Name) && !c.Name!.StartsWith("PART_", StringComparison.Ordinal))
        .Take(2).Select(c => $"{c.GetType().Name}#{c.Name}"));
}
