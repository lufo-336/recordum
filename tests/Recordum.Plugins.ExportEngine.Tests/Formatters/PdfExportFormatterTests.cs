using System.Text;
using System.Text.RegularExpressions;
using Recordum.Core.Enums;
using Recordum.Plugins.Contracts.Export;
using Recordum.Plugins.ExportEngine.Formatters;

namespace Recordum.Plugins.ExportEngine.Tests.Formatters;

public sealed class PdfExportFormatterTests
{
    private static byte[] Write(ExportModel model) => new PdfExportFormatter().Write(model).Document;

    private static void IsPdf(byte[] bytes) => Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));

    private static int Pages(byte[] pdf) => Regex.Count(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page\b");

    [Fact]
    public void Every_section_ends_up_in_a_document()
    {
        // La licenza di QuestPDF si dichiara da sé: chi esporta non deve averlo fatto prima.
        Assert.Equal(ExportFormat.Pdf, new PdfExportFormatter().Format);
        var pdf = Write(SampleModel.Read(SampleModel.Bench,
            SampleModel.Diary($"# Lago\nAl **lago** con *Anna* #amici\n- uno\n3. tre\n> sera\n{SampleModel.PhotoRef()}", SampleModel.Photo(SampleModel.Pixel)),
            new ExportReadingHabit("Corsa", "Azione", "#000000") { Empty = "Nessuna registrazione." }));
        IsPdf(pdf);
        Assert.InRange(Pages(pdf), 1, 2);
    }

    [Fact]
    public void It_declares_its_title_and_language()
    {
        var text = Encoding.Latin1.GetString(Write(SampleModel.Read(ExportSubject.SingleHabit, SampleModel.Bench)));
        Assert.Contains("/Title (Panca)", text, StringComparison.Ordinal);
        Assert.Contains("/Lang (it)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_long_table_goes_on_over_the_pages()
    {
        var rows = Enumerable.Range(0, 400).Select(IReadOnlyList<string> (i) => [$"giorno {i}", "", $"{i} kg", ""]).ToList();
        Assert.InRange(Pages(Write(SampleModel.Read(SampleModel.Bench with { Records = SampleModel.Bench.Records! with { Rows = rows } }))), 6, 20);
    }

    [Fact]
    public void Short_rows_stand_side_by_side()
    {
        // Cento giorni fatti sono una pagina, non tre: due colonne strette in mezzo al foglio lo lasciavano bianco.
        var rows = Enumerable.Range(0, 100).Select(IReadOnlyList<string> (i) => ["dom 20 dic 2026", "08:05"]).ToList();
        var habit = new ExportReadingHabit("Corsa", "Azione", "#3B82F6") { Records = new ExportTable("Registrazioni", ["Giorno", "Ora"], rows) };
        Assert.Equal(1, Pages(Write(SampleModel.Read(ExportSubject.SingleHabit, habit))));
    }

    [Fact]
    public void A_picture_is_embedded_and_a_broken_one_does_not_stop_the_export()
    {
        var with = Write(SampleModel.ReadBody(SampleModel.PhotoRef(), SampleModel.Photo(SampleModel.Pixel)));
        Assert.Contains("/Subtype /Image", Encoding.Latin1.GetString(with), StringComparison.Ordinal);
        foreach (var bad in new byte[]?[] { null, [], [.. "not an image"u8] })
            IsPdf(Write(SampleModel.ReadBody($"testo {SampleModel.PhotoRef()}", SampleModel.Photo(bad))));
    }

    [Theory]
    [InlineData("🏃 Corsa 日本語 العربية")]
    [InlineData("Unaparolalunghissimasenzaspaziunaparolalunghissimasenzaspaziunaparolalunghissimasenzaspaziunaparolalunghissimasenzaspazi")]
    [InlineData("")]
    [InlineData("\u0001\u0007 controlli")]
    public void No_text_of_the_user_stops_the_export(string text)
        => IsPdf(Write(SampleModel.Read(
            SampleModel.Bench with { Name = text, Kind = text, Description = text, Records = new ExportTable(text, [text, text, text, text, text], [[text, text, text, text, text]]) },
            SampleModel.Diary(text) with { Name = text })));

    [Fact]
    public void A_habit_with_many_measures_still_fits()
    {
        var headers = Enumerable.Range(0, 12).Select(i => $"Misura {i}").ToList();
        IsPdf(Write(SampleModel.Read(SampleModel.Bench with { Records = new ExportTable("Registrazioni", headers, [headers]) })));
    }
}
