using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace Recordum.UI.Tests.Styles;

/// <summary>Un controllo che disegna le sue scritte non eredita il carattere: <c>FontFamily.Default</c> è quello del sistema
/// (Segoe UI, DejaVu…), non Inter, e i mesi della mappa stonavano col resto della scheda.</summary>
public class DrawnTextTests
{
    [Fact]
    public void Drawn_text_uses_the_typeface_of_the_app()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Recordum.slnx"))) root = Path.GetDirectoryName(root)!;
        var drawing = Directory.EnumerateFiles(Path.Combine(root, "src", "Recordum.UI"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[/\\](obj|bin)[/\\]"))
            .Select(f => (Name: Path.GetFileName(f), Text: File.ReadAllText(f)))
            .Where(f => f.Text.Contains("new Typeface(", StringComparison.Ordinal)).ToList();

        drawing.Select(f => f.Name).Should().Contain(["HeatGrid.cs", "TogetherGrid.cs", "ChartPlot.cs"], "la ricerca deve trovarli");
        drawing.Where(f => f.Text.Contains("FontFamily.Default", StringComparison.Ordinal)).Select(f => f.Name).Should().BeEmpty();
    }
}
