using System.Xml.Linq;
using FluentAssertions;
using Xunit;

namespace Recordum.Presentation.Tests.Resources;

/// <summary>Guardia del glossario (Onda Giornata, Task 1): le parole vietate dall'autore non devono comparire
/// nei file .resx di Strings. Ogni test fallisce elencando 'chiave: valore', una violazione per riga.</summary>
public sealed class GlossaryGuardTests
{
    private static readonly string[] s_italianForbiddenWords =
    [
        "streak",
        "resistenza",
        "resistere",
        "journal",
        "template",
        "pulit",
        "ho ceduto",
        "gesto primario",
        "pianificazione",
        "completament"
    ];

    private static readonly string[] s_englishForbiddenWords =
    [
        "resistance",
        "clean",
        "gave in",
        "attempt"
    ];

    /// <summary>Parole di chi scrive il programma: per chi lo usa ci sono un gruppo e le sue abitudini, non «parent» e «children».</summary>
    private static readonly string[] s_programmerWords =
        ["child", "parent", "node", "session-mode", "resistance", "snapshot", "abort", "globally", "figli", "genitor", "nodo", "pre-ripristino"];

    /// <summary>L'inglese dell'app è quello di «Color», «Favorites» e «Customize»: le grafie dell'altro stonano accanto.</summary>
    private static readonly string[] s_britishSpellings =
        ["colour", "favourite", "organis", "customis", "recognis", "litre", "metre", "centre", "labelled", "cancelled", "grey", "licence", "catalogue"];

    [Theory]
    [InlineData("Strings.resx")]
    [InlineData("Strings.it.resx")]
    public void No_text_speaks_like_a_programmer(string file) => Using(file, s_programmerWords).Should().BeEmpty();

    [Fact]
    public void English_is_spelled_one_way() => Using("Strings.resx", s_britishSpellings).Should().BeEmpty();

    private static List<string> Using(string file, string[] words) =>
        [.. LoadResx(file).Where(x => words.Any(w => System.Text.RegularExpressions.Regex.IsMatch(x.Value, $@"\b{w}|{w}s?\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)))
            .Select(x => $"{x.Key}: {x.Value}")];

    [Fact]
    public void Italian_values_avoid_forbidden_words()
    {
        var italian = LoadResx("Strings.it.resx");
        var violations = new List<string>();

        foreach (var (key, value) in italian)
        {
            var hasForbiddenWord = s_italianForbiddenWords.Any(w => value.Contains(w, StringComparison.OrdinalIgnoreCase));
            var hasStreakSerie = key.Contains("Streak", StringComparison.OrdinalIgnoreCase)
                && value.Contains("serie", StringComparison.OrdinalIgnoreCase);
            var hasAbstinenceTentativ = (key.Contains("Abstinence", StringComparison.OrdinalIgnoreCase) || key.Contains("Resistance", StringComparison.OrdinalIgnoreCase))
                && value.Contains("tentativ", StringComparison.OrdinalIgnoreCase);

            if (hasForbiddenWord || hasStreakSerie || hasAbstinenceTentativ)
            {
                violations.Add($"{key}: {value}");
            }
        }

        if (violations.Count > 0)
        {
            Assert.Fail(string.Join(Environment.NewLine, violations));
        }

        violations.Should().BeEmpty();
    }

    [Fact]
    public void English_values_avoid_forbidden_words()
    {
        var english = LoadResx("Strings.resx");
        var violations = new List<string>();

        foreach (var (key, value) in english)
        {
            var isTargetKey = key.Contains("Abstinence", StringComparison.OrdinalIgnoreCase)
                || key.Contains("Resistance", StringComparison.OrdinalIgnoreCase)
                || key.Contains("HabitType", StringComparison.OrdinalIgnoreCase);

            if (isTargetKey && s_englishForbiddenWords.Any(w => value.Contains(w, StringComparison.OrdinalIgnoreCase)))
            {
                violations.Add($"{key}: {value}");
            }
        }

        if (violations.Count > 0)
        {
            Assert.Fail(string.Join(Environment.NewLine, violations));
        }

        violations.Should().BeEmpty();
    }

    /// <summary>TEL5-6: sotto una cifra della testa, "1 di fila" si leggeva "una registrazione". La serie conta
    /// giorni, e la didascalia lo dice.</summary>
    [Theory]
    [InlineData("Strings.resx", "days")]
    [InlineData("Strings.it.resx", "giorni")]
    public void Streak_figure_captions_name_their_unit(string file, string unit)
    {
        var values = LoadResx(file);
        string[] keys = ["Figures.CurrentStreak", "Figures.BestStreak", "Figures.GoalStreak", "Figures.Streak"];

        var violations = keys
            .Where(k => !values[k].Contains(unit, StringComparison.OrdinalIgnoreCase))
            .Select(k => $"{k}: {values[k]}")
            .ToList();

        violations.Should().BeEmpty();
    }

    [Fact]
    public void Every_key_exists_in_both_languages()
    {
        var english = LoadResx("Strings.resx");
        var italian = LoadResx("Strings.it.resx");

        var missingInItalian = english.Keys
            .Where(k => !italian.ContainsKey(k))
            .OrderBy(k => k, StringComparer.Ordinal)
            .Select(k => $"{k}: (missing in Strings.it.resx)");

        var missingInEnglish = italian.Keys
            .Where(k => !english.ContainsKey(k))
            .OrderBy(k => k, StringComparer.Ordinal)
            .Select(k => $"{k}: (missing in Strings.resx)");

        var violations = missingInItalian.Concat(missingInEnglish).ToList();

        if (violations.Count > 0)
        {
            Assert.Fail(string.Join(Environment.NewLine, violations));
        }

        violations.Should().BeEmpty();
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current != null)
        {
            var candidate = Path.Combine(current.FullName, "src", "Recordum.Presentation", "Resources", "Strings.resx");
            if (File.Exists(candidate))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        current = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (current != null)
        {
            var candidate = Path.Combine(current.FullName, "src", "Recordum.Presentation", "Resources", "Strings.resx");
            if (File.Exists(candidate))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new FileNotFoundException("Could not locate repository root containing src/Recordum.Presentation/Resources/Strings.resx");
    }

    private static Dictionary<string, string> LoadResx(string fileName)
    {
        var repoRoot = FindRepositoryRoot();
        var fullPath = Path.Combine(repoRoot, "src", "Recordum.Presentation", "Resources", fileName);
        using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var doc = XDocument.Load(stream);

        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        if (doc.Root != null)
        {
            foreach (var dataElement in doc.Root.Elements("data"))
            {
                var name = dataElement.Attribute("name")?.Value;
                if (!string.IsNullOrEmpty(name))
                {
                    dict[name] = dataElement.Element("value")?.Value ?? string.Empty;
                }
            }
        }

        return dict;
    }
}
