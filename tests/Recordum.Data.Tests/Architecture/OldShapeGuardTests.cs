using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace Recordum.Data.Tests.Architecture;

/// <summary>
/// Quanto resta della forma vecchia delle abitudini (piano «Abitudini a elementi», passo 1). I numeri possono solo scendere: se salgono, qualcuno ha
/// scritto codice nuovo sulla forma vecchia; se scendono, si abbassa la costante, così non si può risalire fin lì.
/// </summary>
public sealed partial class OldShapeGuardTests
{
    private const int LinesNamingTheTypeInSource = 318;
    private const int LinesNamingTheTypeInTests = 1359;
    private const int DirectWritesInDataTests = 349;   // fuori dalle eccezioni qui sotto

    /// <summary>I file in cui una riga si scrive a mano perché è <b>la riga</b> che si prova, non l'abitudine. Aggiungerne uno è una decisione.</summary>
    private static readonly Dictionary<string, string> WritesItsOwnRows = new(StringComparer.Ordinal)
    {
        ["Schema/"] = "provano vincoli e cascate, riga per riga",
        ["Mapping/"] = "provano come un'entità si scrive nelle colonne",
        ["Fixtures/Sync/SyncSeed.cs"] = "una riga per ogni tabella che viaggia con «Unisci»",
        ["Sync/RowRulesTests.cs"] = "provano i vincoli di una riga sola dopo un'unione",
    };

    [GeneratedRegex(@"\bHabitType\b")]
    private static partial Regex NamesTheType();

    [GeneratedRegex(@"HabitType\.")]
    private static partial Regex PicksAType();

    [GeneratedRegex(@"\.(HabitNodes|HabitConfigs|Elements|Blocks|HabitBlocks|Completions|CompletionValues|CompletionRounds|Notes|ActiveTimers|Goals|ChartSeries)\.(Add|AddRange|AddAsync|AddRangeAsync)\(")]
    private static partial Regex WritesATable();

    [Fact]
    public void The_type_of_a_habit_is_named_less_and_less_in_the_source() =>
        Check(Count("src", NamesTheType(), ".cs", ".axaml"), LinesNamingTheTypeInSource, "un'abitudine non ha più un tipo: usa il suo contenuto (HabitShape)");

    [Fact]
    public void Tests_pick_a_type_less_and_less() =>
        Check(Count("tests", PicksAType(), ".cs"), LinesNamingTheTypeInTests, "una prova costruisce un'abitudine con HabitRecipe, che dice che cosa si segna");

    [Fact]
    public void Data_tests_write_less_and_less_by_hand() =>
        Check([.. Count(Path.Combine("tests", "Recordum.Data.Tests"), WritesATable(), ".cs")
                .Where(line => !WritesItsOwnRows.Keys.Any(k => line.StartsWith("tests/Recordum.Data.Tests/" + k, StringComparison.Ordinal)))],
            DirectWritesInDataTests, "una prova scrive nel database con HabitRecipe e RecordSeed");

    private static void Check(IReadOnlyList<string> found, int allowed, string instead)
    {
        found.Count.Should().BeLessThanOrEqualTo(allowed, "il numero può solo scendere: {0}", instead);
        found.Count.Should().Be(allowed, "ce ne sono meno: abbassa la costante a {0}, così non si torna indietro", found.Count);
    }

    /// <summary>Le righe, non le occorrenze. Fuori: le migrazioni, il costruttore di prova, questa guardia e il ponte (<c>Bridge/</c>), che i nomi vecchi devono dirli.</summary>
    private static List<string> Count(string folder, Regex what, params string[] extensions)
    {
        var root = Path.Combine(FindRepoRoot(), folder);
        var found = new List<string>();
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            if (!extensions.Contains(Path.GetExtension(file), StringComparer.Ordinal)) continue;
            var parts = Path.GetRelativePath(FindRepoRoot(), file).Replace('\\', '/').Split('/');
            if (parts.Intersect(["obj", "bin", "Migrations", "Bridge", "Recordum.TestKit", "OldShapeGuardTests.cs"], StringComparer.Ordinal).Any()) continue;
            found.AddRange(File.ReadLines(file).Where(line => what.IsMatch(line)).Select(line => $"{string.Join('/', parts)}: {line.Trim()}"));
        }

        return found;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Recordum.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Recordum.slnx non trovato risalendo da " + AppContext.BaseDirectory);
    }
}
