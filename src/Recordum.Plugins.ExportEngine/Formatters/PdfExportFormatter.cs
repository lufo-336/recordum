using System.Text.RegularExpressions;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Recordum.Core.Enums;
using Recordum.Core.Text;
using Recordum.Plugins.Contracts.Export;

namespace Recordum.Plugins.ExportEngine.Formatters;

/// <summary>Pagine A4 da leggere, stampare o portare dal medico: cifre, mappa, tabella e voci di ogni abitudine, coi titoli
/// che un lettore di schermo riconosce. Le voci sono nel carattere del diario, come nell'app.</summary>
public sealed partial class PdfExportFormatter : ExportFormatterBase
{
    private const string Ink = "#1F1F1D", Muted = "#6B6A65", Rule = "#DEDDD8";
    private const string Sans = "Lato", Serif = "Source Serif 4";
    private const float Margin = 42;

    private static readonly Lock s_gate = new();
    private static bool s_ready;

    public override ExportFormat Format => ExportFormat.Pdf;

    public override ExportOutput Write(ExportModel model)
    {
        var reading = Reading(model);
        Prepare();
        return ExportOutput.Single(Compose(reading, model.Subject == ExportSubject.SingleHabit && reading.Habits.Count == 1).GeneratePdf());
    }

    /// <summary>Licenza e caratteri alla prima scrittura e non all'avvio: toccare QuestPDF ne carica la parte nativa, e chi
    /// non esporta non deve aspettarla — né restare senza app se su quel sistema non parte.</summary>
    internal static void Prepare()
    {
        lock (s_gate)
        {
            if (s_ready) return;
            QuestPDF.Settings.License = LicenseType.Community;
            // Una lettera che il carattere non ha (un'emoji, un nome in giapponese) si cerca fra quelli del sistema; se non
            // c'è resta un quadratino, non un export fallito.
            QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = false;
            foreach (var style in new[] { "Regular", "It", "Bold", "BoldIt" })
            {
                using var font = typeof(PdfExportFormatter).Assembly.GetManifestResourceStream($"SourceSerif4-{style}.ttf");
                if (font is not null) FontManager.RegisterFontWithCustomName(Serif, font);
            }
            s_ready = true;
        }
    }

    internal static IDocument Compose(ExportReading r, bool one) => Document.Create(doc => doc.Page(page =>
    {
        page.Size(PageSizes.A4);
        page.Margin(Margin);
        page.DefaultTextStyle(s => s.FontFamily(Sans).FontSize(9.5f).FontColor(Ink).LineHeight(1.35f));
        // Dalla seconda pagina in poi il titolo resta in piccolo: un foglio sciolto dice ancora di che cos'è.
        page.Header().SkipOnce().PaddingBottom(14).Text(Clean(r.Title)).FontSize(8).FontColor(Muted);
        page.Content().Column(col =>
        {
            col.Item().Element(c => Named(c, one ? r.Habits[0].ColorHex : null)).SemanticHeader1().Text(Clean(r.Title)).FontSize(21).Bold().LineHeight(1.2f);
            col.Item().PaddingTop(4).Text(Clean(r.Period)).FontColor(Muted);
            col.Item().Text(Clean(r.Generated)).FontColor(Muted).FontSize(8);
            if (r.Habits.Count > 1) col.Item().Element(c => Contents(c, r));
            for (var i = 0; i < r.Habits.Count; i++) Habit(col, r, i, one);
        });
        page.Footer().PaddingTop(10).AlignRight().DefaultTextStyle(s => s.FontSize(8).FontColor(Muted)).Text(t => PageNumber(t, r.Page));
    })).WithMetadata(new DocumentMetadata
    {
        Title = Clean(r.Title), Language = r.Language, Creator = "Recordum", Producer = "Recordum",
    });

    /// <summary>Il nome di un'abitudine con la barra del suo colore, come nelle righe dell'app.</summary>
    private static IContainer Named(IContainer c, string? color)
        => color is null ? c : c.BorderLeft(3).BorderColor(MapSvg.Color(color)).PaddingLeft(8);

    private static void Contents(IContainer container, ExportReading r) => container.PaddingTop(18).Column(col =>
    {
        if (r.Contents.Length > 0) col.Item().PaddingBottom(4).SemanticHeader2().Text(Clean(r.Contents)).SemiBold();
        for (var i = 0; i < r.Habits.Count; i++)
        {
            var (name, section) = (Clean(r.Habits[i].Name), $"h{i}");
            col.Item().SectionLink(section).Row(row =>
            {
                row.RelativeItem().Text(name);
                row.ConstantItem(40).AlignRight().Text(t => t.BeginPageNumberOfSection(section).FontColor(Muted));
            });
        }
    });

    /// <summary>Lo spazio che un titolo pretende sotto di sé: se in fondo alla pagina non c'è, comincia in quella dopo. Va sul
    /// titolo insieme a ciò che introduce: da solo ci sta sempre, e resterebbe l'ultima riga del foglio.</summary>
    private const float Company = 95, EntryCompany = 62;

    private static void Habit(ColumnDescriptor page, ExportReading r, int index, bool one)
    {
        var h = r.Habits[index];
        page.Item().Section($"h{index}").EnsureSpace(Company).Column(col =>
        {
            // Lo stacco sta sulla prima riga e non sul blocco: un blocco che continua lo ripeterebbe in cima a ogni pagina.
            col.Item().Height(one ? 14 : 30);
            if (!one) col.Item().Element(c => Named(c, h.ColorHex)).SemanticHeader2().Text(Clean(h.Name)).FontSize(15).Bold().LineHeight(1.2f);
            col.Item().PaddingTop(3).Text(Clean(h.Kind)).FontColor(Muted);
            if (h.Description is { } description) col.Item().PaddingTop(4).Text(Clean(description));
            if (h.Empty is { } empty) col.Item().PaddingTop(8).Text(Clean(empty));
            if (h.Facts.Count > 0) col.Item().PaddingTop(12).Element(c => Facts(c, h.Facts));

            if (h.Map is { } map)
                col.Item().PaddingTop(16).ShowEntire().Column(c =>
                {
                    c.Item().PaddingBottom(4).Text(Clean(map.Caption)).FontColor(Muted).FontSize(8.5f);
                    // 53 settimane riempiono la riga; una mappa più corta tiene la stessa grandezza dei quadratini.
                    c.Item().Width(Math.Min(PageSizes.A4.Width - 2 * Margin, MapSvg.Width(map) * 0.69f))
                        .SemanticImage(Clean(map.Caption)).Svg(MapSvg.Draw(map, h.ColorHex, Muted, Sans)).FitWidth();
                });

            if (h.Records is { } table) col.Item().EnsureSpace(Company).Element(c => Table(c, table));

            for (var i = 0; i < h.Entries.Count; i++)
            {
                var entry = h.Entries[i];
                var title = i == 0 ? h.EntriesTitle : null;
                col.Item().EnsureSpace(title is null ? EntryCompany : Company).Element(c => Entry(c, r, entry, title));
            }
        });
    }

    /// <summary>Le cifre su tre colonne: l'etichetta piccola sopra, il valore sotto.</summary>
    private static void Facts(IContainer container, IReadOnlyList<ExportFact> facts) => container.Column(col =>
    {
        col.Spacing(8);
        foreach (var three in facts.Chunk(3))
            col.Item().Row(row =>
            {
                row.Spacing(16);
                foreach (var f in three)
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().Text(Clean(f.Label)).FontSize(8.5f).FontColor(Muted);
                        c.Item().Text(Clean(f.Value)).SemiBold();
                    });
                for (var i = three.Length; i < 3; i++) row.RelativeItem();
            });
    });

    private static void Table(IContainer container, ExportTable table)
    {
        if (table.Headers.Count == 0) return;
        container.Column(col =>
        {
            col.Item().PaddingTop(18).PaddingBottom(5).SemanticHeader3().Text(Clean(table.Title)).FontSize(11.5f).SemiBold();
            var widths = Enumerable.Range(0, table.Headers.Count).Select(i => Weight(table, i)).ToArray();
            var beside = Beside(table, widths);
            var body = col.Item().DefaultTextStyle(s => s.FontSize(widths.Length > 7 ? 7.5f : 8.5f));
            if (beside == 1) Rows(body, table, widths);
            else
                body.MultiColumn(m =>
                {
                    m.Columns(beside);
                    m.Spacing(Gutter);
                    m.BalanceHeight();
                    m.Content().Element(c => Rows(c, table, widths));
                });
        });
    }

    private const float Gutter = 26;

    /// <summary>Quante volte la tabella sta affiancata: «giorno, ora» di un anno è un foglio, non sei quasi bianchi.</summary>
    private static int Beside(ExportTable table, float[] widths)
    {
        if (table.Rows.Count <= 12) return 1;
        var needs = widths.Sum(w => w * 4.7f + 8);
        return Math.Clamp((int)((PageSizes.A4.Width - 2 * Margin + Gutter) / (needs + Gutter)), 1, 3);
    }

    private static void Rows(IContainer container, ExportTable table, float[] widths) => container.Table(t =>
    {
        t.ColumnsDefinition(c =>
        {
            foreach (var w in widths) c.RelativeColumn(w);
        });
        t.Header(head =>
        {
            foreach (var h in table.Headers)
                head.Cell().BorderBottom(0.75f).BorderColor(Rule).PaddingRight(8).PaddingBottom(3).Text(Clean(h)).SemiBold().FontColor(Muted);
        });
        foreach (var row in table.Rows)
        {
            var goesOn = row.Count > 0 && row[0].Length == 0;   // un'altra serie della stessa registrazione
            for (var i = 0; i < widths.Length; i++)
                t.Cell().BorderTop(goesOn ? 0 : 0.5f).BorderColor(Rule).PaddingRight(8).PaddingVertical(2.5f).Text(i < row.Count ? Clean(row[i]) : "");
        }
    });

    /// <summary>Larga quanto ciò che contiene, entro un minimo e un massimo: una nota lunga non schiaccia le ore.</summary>
    private static float Weight(ExportTable table, int column)
        => Math.Clamp(Math.Max(table.Headers[column].Length, table.Rows.Count == 0 ? 0 : table.Rows.Max(r => column < r.Count ? r[column].Length : 0)), 6, 42);

    private static void Entry(IContainer container, ExportReading r, ExportEntry entry, string? title) => container.SemanticArticle().Column(col =>
    {
        if (title is not null) col.Item().PaddingTop(6).SemanticHeader3().Text(Clean(title)).FontSize(11.5f).SemiBold();
        col.Item().PaddingTop(12).Text(Clean(entry.When)).FontSize(8.5f).SemiBold().FontColor(Muted);
        if (entry.Tags.Count > 0) col.Item().Text(Clean(string.Join("  ", entry.Tags.Select(t => "#" + t)))).FontSize(8.5f).FontColor(Muted);
        foreach (var b in EntryBody.Read(entry)) Body(col.Item().PaddingTop(4).DefaultTextStyle(s => s.FontFamily(Serif, Sans).FontSize(10.5f).LineHeight(1.4f)), r, b);
    });

    private static void Body(IContainer c, ExportReading r, BodyBlock b)
    {
        switch (b.Kind)
        {
            case BodyKind.Heading:
                c.PaddingTop(4).SemanticHeader4().DefaultTextStyle(s => s.FontSize(b.Level == 1 ? 14 : b.Level == 2 ? 12.5f : 11.5f).Bold()).Text(t => Runs(t, b.Lines));
                break;
            case BodyKind.Bullets or BodyKind.Numbers:
                c.Column(col =>
                {
                    foreach (var line in b.Lines)
                        col.Item().Row(row =>
                        {
                            row.ConstantItem(b.Kind == BodyKind.Bullets ? 12 : 22).Text(b.Kind == BodyKind.Bullets ? "•" : $"{line.Number}.").FontColor(Muted);
                            row.RelativeItem().Text(t => Runs(t, [line]));
                        });
                });
                break;
            case BodyKind.Quote:
                c.BorderLeft(2).BorderColor(Rule).PaddingLeft(9).DefaultTextStyle(s => s.FontColor(Muted)).Text(t => Runs(t, b.Lines));
                break;
            case BodyKind.Photo when b.Photo is { Content: { } bytes } photo && Pictures.Upright(bytes) is { } picture:
                c.PaddingVertical(4).MaxHeight(300).MaxWidth(360).SemanticImage(Clean(photo.Filename)).Image(picture).FitArea();
                break;
            case BodyKind.Photo:
                c.Text(Clean(Missing(r, b.PhotoName))).FontFamily(Sans).FontSize(8.5f).FontColor(Muted);
                break;
            default:
                c.Text(t => Runs(t, b.Lines));
                break;
        }
    }

    private static void Runs(TextDescriptor text, List<BodyLine> lines)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0) text.Span("\n");
            foreach (var run in lines[i].Runs)
            {
                var span = text.Span(Clean(run.Text));
                if (run.Bold) span.Bold();
                if (run.Italic) span.Italic();
                if (run.IsTag) span.FontColor(Muted);
            }
        }
    }

    /// <summary>«Pagina {0} di {1}» coi numeri al loro posto, che il documento sa solo alla fine.</summary>
    private static void PageNumber(TextDescriptor text, string format)
    {
        var from = 0;
        foreach (Match m in Placeholder().Matches(format))
        {
            text.Span(format[from..m.Index]);
            if (m.Value == "{0}") text.CurrentPageNumber(); else text.TotalPages();
            from = m.Index + m.Length;
        }
        text.Span(format[from..]);
    }

    [GeneratedRegex(@"\{[01]\}")]
    private static partial Regex Placeholder();

    /// <summary>Senza i caratteri di controllo, che in un PDF sono quadratini; a capo e tabulazioni restano.</summary>
    private static string Clean(string s) => Controls().Replace(s.ReplaceLineEndings("\n"), "");

    [GeneratedRegex(@"[\p{Cc}-[\n\t]]")]
    private static partial Regex Controls();
}
