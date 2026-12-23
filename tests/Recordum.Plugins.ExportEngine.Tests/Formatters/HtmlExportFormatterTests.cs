using System.Text;
using Recordum.Core.Enums;
using Recordum.Plugins.Contracts.Export;
using Recordum.Plugins.ExportEngine.Formatters;

namespace Recordum.Plugins.ExportEngine.Tests.Formatters;

public sealed class HtmlExportFormatterTests
{
    private static string Html(ExportModel model) => Encoding.UTF8.GetString(new HtmlExportFormatter().Write(model).Document);

    private static void Has(string text, string html) => Assert.Contains(text, html, StringComparison.Ordinal);
    private static void HasNot(string text, string html) => Assert.DoesNotContain(text, html, StringComparison.Ordinal);

    [Fact]
    public void The_page_stands_alone_and_never_calls_the_network()
    {
        // Il file si apre da una chiavetta anche fra dieci anni, e aprirlo non deve dire a nessuno che lo si sta leggendo.
        var html = Html(SampleModel.Read(SampleModel.Bench, SampleModel.Diary($"ecco {SampleModel.PhotoRef()}", SampleModel.Photo(SampleModel.Pixel))));
        Assert.StartsWith("<!DOCTYPE html>\n<html lang=\"it\">", html, StringComparison.Ordinal);
        Has("<meta charset=\"utf-8\">", html);
        Has("name=\"viewport\"", html);
        Has("Content-Security-Policy\" content=\"default-src 'none'; img-src data:; style-src 'unsafe-inline'\"", html);
        HasNot("http:", html.Replace("http://www.w3.org/2000/svg", "", StringComparison.Ordinal));
        HasNot("https:", html);
        HasNot("<script", html);
        Assert.Empty(new HtmlExportFormatter().Write(SampleModel.Read(SampleModel.Bench)).Files);
    }

    [Fact]
    public void It_follows_the_light_or_dark_of_who_reads_and_prints()
    {
        var html = Html(SampleModel.Read(SampleModel.Bench));
        Has("prefers-color-scheme: dark", html);
        Has("@media print", html);
    }

    [Fact]
    public void One_habit_has_its_name_once_and_no_list()
    {
        var html = Html(SampleModel.Read(ExportSubject.SingleHabit, SampleModel.Bench));
        Has("<title>Panca</title>", html);
        Has("<h1>Panca</h1>", html);
        HasNot("<h2>Panca", html);
        HasNot("<nav", html);
        Has("Contatore · Palestra", html);
        Has("Tre volte a settimana", html);
    }

    [Fact]
    public void Several_habits_open_with_a_list_that_jumps_to_each()
    {
        var html = Html(SampleModel.Read(SampleModel.Bench, SampleModel.Diary("x")));
        Has("<h2>Abitudini</h2>", html);
        Has("<a href=\"#h1\">Panca</a>", html);
        Has("id=\"h2\"", html);
    }

    [Fact]
    public void Figures_and_records_have_the_structure_a_screen_reader_needs()
    {
        var html = Html(SampleModel.Read(SampleModel.Bench));
        Has("<dt>In tutto</dt><dd>20 ripetizioni</dd>", html);
        Has("<caption>Registrazioni</caption>", html);
        Has("<th scope=\"col\">Carico</th>", html);
        Has("<td>Riscaldamento</td><td>40 kg</td><td>spalla | ok<br>bene</td>", html);
    }

    [Fact]
    public void The_map_is_drawn_in_the_colour_of_the_habit_and_described()
    {
        var html = Html(SampleModel.Read(SampleModel.Bench));
        Has("<svg", html);
        Has("role=\"img\" aria-label=\"Mappa dei giorni\"", html);
        Has("fill=\"#3B82F6\" fill-opacity=\"0.25\"", html);
        HasNot("image/png", html);
        Has(">meno</text>", html);
        Assert.Equal(28 + 5, html.Split("<rect").Length - 1);   // dal terzo al trentesimo giorno, più la legenda
    }

    [Fact]
    public void A_map_without_steps_draws_no_legend()
    {
        var html = Html(SampleModel.Read(SampleModel.Bench with { Map = SampleModel.Bench.Map! with { Less = "", More = "" } }));
        Assert.Equal(28, html.Split("<rect").Length - 1);
    }

    [Fact]
    public void Nothing_the_user_wrote_can_become_markup()
    {
        var evil = SampleModel.Bench with
        {
            Name = "<script>alert(1)</script>", Kind = "a&b", ColorHex = "red\"><script>", Description = "<b>x</b>",
            Facts = [new("<i>", "\"")], Records = new ExportTable("t<", ["h<"], [["<img src=x>"]]),
            EntriesTitle = "v<", Entries = [new ExportEntry("w<", "**<img src=x onerror=alert(1)>** #a<b") { Tags = ["<u>"] }],
        };
        var html = Html(SampleModel.Read(evil));
        HasNot("<script", html);
        HasNot("<img src=x", html);
        HasNot("<b>x", html);
        HasNot("<u>", html);
        Has("&lt;script&gt;alert(1)&lt;/script&gt;", html);
        Has("<strong>&lt;img src=x onerror=alert(1)&gt;</strong>", html);
    }

    [Fact]
    public void An_entry_is_read_the_way_the_app_shows_it()
    {
        var html = Html(SampleModel.ReadBody("# Lago\nAl **lago**\ncon *Anna* #amici\n\n- uno\n- due\n\n3. tre\n5. cinque\n> sera"));
        Has("<h4>domenica 20 dicembre 2026, 22:15</h4>", html);
        Has("<h5>Lago</h5>", html);
        Has("<p>Al <strong>lago</strong><br>con <em>Anna</em> <span class=\"tag\">#amici</span></p>", html);
        Has("<ul><li>uno</li><li>due</li></ul>", html);
        Has("<ol><li value=\"3\">tre</li><li value=\"5\">cinque</li></ol>", html);
        Has("<blockquote>sera</blockquote>", html);
        Has("#amici #casa", html);
        HasNot("**", html);
    }

    [Fact]
    public void A_photo_stays_where_it_was_put()
    {
        var html = Html(SampleModel.ReadBody($"prima\n{SampleModel.PhotoRef()}\ndopo", SampleModel.Photo(SampleModel.Pixel)));
        var data = $"<img src=\"data:image/jpeg;base64,{Convert.ToBase64String(SampleModel.Pixel)}\" alt=\"lago.jpg\">";
        Has($"<p>prima</p><figure>{data}</figure><p>dopo</p>", html);
        HasNot("photo:", html);
        Assert.Equal(1, html.Split("base64,").Length - 1);
    }

    [Fact]
    public void A_photo_the_text_does_not_mention_comes_after_it()
        => Has("<p>testo</p><figure><img", Html(SampleModel.ReadBody("testo", SampleModel.Photo(SampleModel.Pixel))));

    [Fact]
    public void A_photo_without_its_bytes_says_so_where_it_was()
    {
        Has("<p class=\"missing\">[foto non disponibile: lago.jpg]</p>", Html(SampleModel.ReadBody(SampleModel.PhotoRef(), SampleModel.Photo(null))));
        HasNot("lago.jpg", Html(SampleModel.ReadBody("testo", SampleModel.Photo(null))));
    }

    [Fact]
    public void An_empty_habit_says_so()
    {
        var html = Html(SampleModel.Read(new ExportReadingHabit("Corsa", "Azione", "#000000") { Empty = "Nessuna registrazione in questo periodo." }));
        Has("Nessuna registrazione in questo periodo.", html);
        HasNot("<table", html);
        HasNot("<dl", html);
    }
}
