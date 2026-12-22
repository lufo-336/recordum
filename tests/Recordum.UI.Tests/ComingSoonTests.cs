using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace Recordum.UI.Tests;

/// <summary>Criterio di rilascio (ROADMAP): nessuna superficie dice «in arrivo». Sul computer è già vero e lo resta; del telefono
/// mancano «Cerca» e «Statistiche».</summary>
public class ComingSoonTests
{
    [Fact]
    public void Nothing_on_the_computer_says_coming_soon()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Recordum.slnx"))) root = Path.GetDirectoryName(root)!;
        var offenders = new[] { "src/Recordum.UI", "src/Recordum.Presentation", "src/Recordum.Desktop" }
            .SelectMany(d => Directory.EnumerateFiles(Path.Combine(root, d), "*.*", SearchOption.AllDirectories))
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".axaml", StringComparison.Ordinal))
                && !f.EndsWith("Strings.Designer.cs", StringComparison.Ordinal) && !Regex.IsMatch(f, @"[/\\](Phone|obj|bin)[/\\]"))
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"Strings\.\w*ComingSoon"))
            .Select(f => Path.GetRelativePath(root, f)).ToList();

        offenders.Should().BeEmpty();
    }
}
