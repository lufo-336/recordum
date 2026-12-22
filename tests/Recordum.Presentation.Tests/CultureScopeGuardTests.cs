using FluentAssertions;
using Xunit;

namespace Recordum.Presentation.Tests;

/// <summary><c>CultureScope</c> cambia la lingua di tutto il processo: fuori dalla collezione che gira da sola, ogni tanto un
/// test di un'altra classe legge metà delle etichette in una lingua e metà nell'altra.</summary>
public class CultureScopeGuardTests
{
    [Fact]
    public void Whoever_changes_the_language_runs_alone()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Recordum.slnx"))) root = root.Parent;
        var sources = Directory.EnumerateFiles(Path.Combine(root!.FullName, "tests", "Recordum.Presentation.Tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && Path.GetFileName(f) is not ("CultureScope.cs" or "CultureScopeGuardTests.cs"))
            .Select(f => (Name: Path.GetFileName(f), Text: File.ReadAllText(f)))
            .Where(f => f.Text.Contains("new CultureScope(", StringComparison.Ordinal)).ToList();

        sources.Should().NotBeEmpty();
        sources.Where(f => !f.Text.Contains("[Collection(ProcessGlobalCultureCollection.Name)]", StringComparison.Ordinal))
            .Select(f => f.Name).Should().BeEmpty();
    }
}
