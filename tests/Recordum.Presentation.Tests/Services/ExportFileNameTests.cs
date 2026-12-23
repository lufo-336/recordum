using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.Tests.Services;

public sealed class ExportFileNameTests
{
    private static readonly DateOnly Day = new(2026, 12, 22);

    [Theory]
    [InlineData("Corsa", "Corsa 2026-12-22.pdf")]
    [InlineData("Palestra / corsa", "Palestra corsa 2026-12-22.pdf")]
    [InlineData("Ore 8:30 \"in piedi\"?", "Ore 8 30 in piedi 2026-12-22.pdf")]
    [InlineData("a\\b*c<d>e|f", "a b c d e f 2026-12-22.pdf")]
    [InlineData("riga\ndue\tcolonne", "riga due colonne 2026-12-22.pdf")]
    [InlineData("...nascosto", "nascosto 2026-12-22.pdf")]
    [InlineData("  Fine.  ", "Fine 2026-12-22.pdf")]
    [InlineData("Panca 🏋️ inclinata", "Panca 🏋️ inclinata 2026-12-22.pdf")]
    [InlineData("読書", "読書 2026-12-22.pdf")]
    [InlineData("CON", "CON 2026-12-22.pdf")]
    public void A_name_becomes_one_that_every_system_accepts(string habit, string expected)
        => ExportFileName.For(habit, Day, ExportFormat.Pdf).Should().Be(expected);

    [Theory]
    [InlineData("")]
    [InlineData("???")]
    [InlineData(" . ")]
    [InlineData(null)]
    public void Without_a_usable_name_the_file_takes_the_one_of_the_app(string? habit)
        => ExportFileName.For(habit, Day, ExportFormat.Csv).Should().Be("Recordum 2026-12-22.csv");

    [Theory]
    [InlineData(ExportFormat.Pdf, ".pdf")]
    [InlineData(ExportFormat.Html, ".html")]
    [InlineData(ExportFormat.Markdown, ".md")]
    [InlineData(ExportFormat.Csv, ".csv")]
    [InlineData(ExportFormat.Json, ".json")]
    public void Every_format_has_its_own_extension(ExportFormat format, string extension)
        => ExportFileName.Extension(format).Should().Be(extension);

    [Fact]
    public void A_very_long_name_is_cut_without_breaking_a_character()
    {
        var name = ExportFileName.For(string.Concat(Enumerable.Repeat("👩‍👩‍👧‍👦", 40)), Day, ExportFormat.Pdf);
        System.Text.Encoding.UTF8.GetByteCount(name).Should().BeLessThanOrEqualTo(200, "255 byte è il limite dei nomi su Linux, e il file accanto ne vuole altri");
        name.Should().EndWith("👩‍👩‍👧‍👦 2026-12-22.pdf");
    }

    [Theory]
    [InlineData("/home/a/Corsa", "/home/a/Corsa.md")]
    [InlineData("/home/a/Corsa.md", "/home/a/Corsa.md")]
    [InlineData("/home/a/Corsa.txt", "/home/a/Corsa.txt")]
    [InlineData("/home/a/Palestra 2.0", "/home/a/Palestra 2.0.md")]
    [InlineData("/home/a/v1.2 finale", "/home/a/v1.2 finale.md")]
    public void A_name_typed_without_an_extension_gets_one(string typed, string expected)
        => ExportFileName.WithExtension(typed, ExportFormat.Markdown, _ => false).Should().Be(expected);

    [Fact]
    public void The_extension_added_here_never_lands_on_a_file_nobody_agreed_to_replace()
    {
        string[] there = ["/home/a/Corsa.md", "/home/a/Corsa (2).md"];
        ExportFileName.WithExtension("/home/a/Corsa", ExportFormat.Markdown, there.Contains).Should().Be("/home/a/Corsa (3).md");
        ExportFileName.WithExtension("/home/a/Corsa.md", ExportFormat.Markdown, there.Contains).Should().Be("/home/a/Corsa.md", "di questo il sistema ha già chiesto");
    }
}
