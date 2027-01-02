using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace Recordum.Data.Tests.Architecture;

/// <summary>Il testo di un modello lo scrive e lo legge <c>TemplatePayloadJson</c> e nessun altro. Erano due lettori, uno nei servizi e uno nel creatore:
/// divergevano, e «Usa» e «Personalizza» davano abitudini diverse.</summary>
public sealed partial class TemplateFormatGuardTests
{
    /// <summary>I file dove <c>PayloadJson</c> è la colonna di un'altra tabella, o i modelli ufficiali scritti a mano (li rilegge SeedDataTests).</summary>
    private static readonly string[] NotATemplate =
        ["AIInsight.cs", "RecordDraft.cs", "AIInsightConfiguration.cs", "RecordDraftConfiguration.cs", "TimerRows.cs", "RunningTimerService.cs", "BlockService.cs", "HabitTemplate.cs", "HabitTemplateSeed.cs"];

    [GeneratedRegex(@"\bPayloadJson\b")]
    private static partial Regex NamesThePayload();

    /// <summary><c>TemplateOutline.Read</c> riceve il testo e lo passa a <c>TemplatePayloadJson</c>.</summary>
    [GeneratedRegex(@"\b(TemplatePayloadJson\.(Read|Write)|TemplateOutline\.Read)\(")]
    private static partial Regex GoesThroughTheFormat();

    [Fact]
    public void Only_the_format_reads_and_writes_a_template()
    {
        var sep = Path.DirectorySeparatorChar;
        var lines = Directory.EnumerateFiles(Path.Combine(FindRepoRoot(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}", StringComparison.Ordinal) && !f.Contains($"{sep}Migrations{sep}", StringComparison.Ordinal) && !NotATemplate.Contains(Path.GetFileName(f)))
            .SelectMany(f => File.ReadLines(f).Select(l => l.Trim()).Where(l => !l.StartsWith("//", StringComparison.Ordinal) && NamesThePayload().IsMatch(l)).Select(l => $"{Path.GetFileName(f)}: {l}"))
            .ToList();

        lines.Should().HaveCountGreaterThan(3, "la guardia deve vedere chi usa i modelli");
        lines.Where(l => !GoesThroughTheFormat().IsMatch(l)).Should().BeEmpty();
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Recordum.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Recordum.slnx non trovato risalendo da " + AppContext.BaseDirectory);
    }
}
