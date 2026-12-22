using System.Text;
using Recordum.Core.Enums;
using Recordum.Plugins.Contracts.Export;
using Recordum.Plugins.ExportEngine.Formatters;

namespace Recordum.Plugins.ExportEngine.Tests.Formatters;

public sealed class MarkdownExportFormatterTests
{
    private static ExportOutput Write(ExportModel model) => new MarkdownExportFormatter().Write(model);
    private static string Text(ExportModel model) => Encoding.UTF8.GetString(Write(model).Document);
    private static void Has(string text, string md) => Assert.Contains(text, md, StringComparison.Ordinal);

    [Fact]
    public void One_habit_reads_from_its_name_down()
    {
        var md = Text(SampleModel.Read(ExportSubject.SingleHabit, SampleModel.Bench));
        Assert.StartsWith("# Panca\n\nContatore · Palestra\n\nTre volte a settimana\n\n", md, StringComparison.Ordinal);
        Has("*23 novembre 2026 – 22 dicembre 2026 · Esportato con Recordum · 22 dicembre 2026, 18:30*", md);
        Has("- **In tutto**: 20 ripetizioni\n- **Media**: 10\n", md);
        Has("## Registrazioni\n", md);
        Assert.DoesNotContain("## Panca", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Several_habits_have_a_heading_each()
    {
        var md = Text(SampleModel.Read(SampleModel.Bench, SampleModel.Diary("x")));
        Assert.StartsWith("# Tutte le abitudini\n", md, StringComparison.Ordinal);
        Has("## Panca\n", md);
        Has("### Registrazioni\n", md);
        Has("## Diario\n", md);
    }

    [Fact]
    public void A_table_survives_pipes_and_line_breaks_in_the_text()
    {
        var md = Text(SampleModel.Read(ExportSubject.SingleHabit, SampleModel.Bench));
        Has("| Giorno | Serie | Carico | Nota |\n| --- | --- | --- | --- |\n", md);
        Has("| dom 20 dic 2026 | Riscaldamento | 40 kg | spalla \\| ok<br>bene |\n", md);
    }

    [Fact]
    public void A_name_with_marks_stays_the_name()
        => Has("## \\*Palestra\\_2\\* \\[A\\]\n", Text(SampleModel.Read(SampleModel.Bench with { Name = "*Palestra_2* [A]" }, SampleModel.Diary("x"))));

    [Fact]
    public void An_entry_is_the_text_of_the_user_with_its_line_breaks()
    {
        // Una poesia: senza i due spazi a fine riga molti lettori la mettono tutta su una riga sola.
        var md = Text(SampleModel.ReadBody("# Lago\nprimo verso\nsecondo verso\n\n- **uno**\n- due"));
        Has("## Voci\n\n### domenica 20 dicembre 2026, 22:15\n\n#amici #casa\n\n# Lago\nprimo verso  \nsecondo verso\n\n- **uno**\n- due\n", md);
    }

    [Fact]
    public void Photos_are_files_beside_the_document()
    {
        var other = Guid.Parse("bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb");
        var o = Write(SampleModel.ReadBody($"ecco {SampleModel.PhotoRef()} qui", SampleModel.Photo([1, 2]), SampleModel.Photo([3], id: other)));
        var md = Encoding.UTF8.GetString(o.Document);

        Has($"ecco ![lago.jpg](images/{SampleModel.PhotoId:N}.jpg) qui", md);
        Has($"\n\n![lago.jpg](images/{other:N}.jpg)", md);
        Assert.DoesNotContain("photo:", md, StringComparison.Ordinal);
        Assert.Equal([$"images/{SampleModel.PhotoId:N}.jpg", $"images/{other:N}.jpg"], o.Files.Select(f => f.RelativePath));
        Assert.Equal([1, 2], o.Files[0].Content);
    }

    [Fact]
    public void A_photo_without_its_bytes_says_so_and_writes_no_file()
    {
        var o = Write(SampleModel.ReadBody(SampleModel.PhotoRef(), SampleModel.Photo(null)));
        Assert.Empty(o.Files);
        Has("[foto non disponibile: lago.jpg]", Encoding.UTF8.GetString(o.Document));
    }

    [Fact]
    public void An_empty_habit_says_so()
        => Has("Nessuna registrazione.", Text(SampleModel.Read(new ExportReadingHabit("Corsa", "Azione", "#000000") { Empty = "Nessuna registrazione." })));
}
