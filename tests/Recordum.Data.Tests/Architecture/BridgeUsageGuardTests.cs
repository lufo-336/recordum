using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace Recordum.Data.Tests.Architecture;

/// <summary>
/// Quante righe passano ancora dal ponte (<c>Recordum.Core.Bridge</c>). Il numero può solo scendere: una schermata rifatta usa i servizi nuovi, e quando arriva
/// a zero il ponte si cancella (passo 5 delle abitudini a elementi).
/// </summary>
public sealed class BridgeUsageGuardTests
{
    private const int LinesOnTheBridge = 821;

    private static readonly string[] Names = [.. typeof(Old.HabitNode).Assembly.GetTypes().Where(t => t.IsPublic && t.Namespace == "Recordum.Core.Bridge").Select(t => t.Name)];

    /// <summary>I nomi che hanno anche una riga vera: contano solo dove l'alias del progetto li porta nel ponte, o scritti <c>Old.Nome</c>.</summary>
    private static readonly string[] Doubles = [.. Names.Where(n => typeof(Old.HabitNode).Assembly.GetType("Recordum.Core.Models." + n) is not null)];

    [Fact]
    public void The_names_are_read_from_the_bridge()
    {
        Doubles.Should().HaveCount(6);
        Names.Should().Contain(["HabitType", "ICompletionService", "OldView", "HabitNode"]);
    }

    [Fact]
    public void Fewer_and_fewer_lines_go_through_the_bridge()
    {
        var found = Directory.EnumerateDirectories(Path.Combine(FindRepoRoot(), "src")).SelectMany(Count).ToList();

        found.Count.Should().BeLessThanOrEqualTo(LinesOnTheBridge, "il numero può solo scendere: il codice nuovo usa HabitContent, HabitShape e i servizi nuovi");
        found.Count.Should().Be(LinesOnTheBridge, "ce ne sono meno: abbassa la costante a {0}, così non si torna indietro", found.Count);
    }

    private static IEnumerable<string> Count(string project)
    {
        var aliases = Path.Combine(project, "BridgeAliases.cs");
        var onTheBridge = File.Exists(aliases) && File.ReadAllText(aliases).Contains("HabitNode = Recordum.Core.Bridge.", StringComparison.Ordinal);
        var names = string.Join('|', onTheBridge ? Names : Names.Except(Doubles));
        var uses = new Regex($@"\b({names})\b|\bOld\.({string.Join('|', Doubles)})\b", RegexOptions.CultureInvariant);

        foreach (var file in Directory.EnumerateFiles(project, "*", SearchOption.AllDirectories))
        {
            if (Path.GetExtension(file) is not (".cs" or ".axaml")) continue;
            var parts = Path.GetRelativePath(project, file).Replace('\\', '/').Split('/');
            if (parts.Intersect(["obj", "bin", "Migrations", "Bridge", "BridgeAliases.cs"], StringComparer.Ordinal).Any()) continue;
            foreach (var line in File.ReadLines(file).Select(l => l.Trim()))
                if (!line.StartsWith("//", StringComparison.Ordinal) && uses.IsMatch(line)) yield return $"{string.Join('/', parts)}: {line}";
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Recordum.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Recordum.slnx non trovato risalendo da " + AppContext.BaseDirectory);
    }
}
