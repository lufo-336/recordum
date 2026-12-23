using System.Globalization;
using System.Text;
using Recordum.Core.Enums;
using Recordum.Core.Text;
using Recordum.Plugins.Contracts.Export;
using static Recordum.Plugins.ExportEngine.MapSvg;

namespace Recordum.Plugins.ExportEngine.Formatters;

/// <summary>Una pagina sola, con le foto dentro, che si apre in qualunque browser senza rete e segue il chiaro o lo scuro
/// di chi legge.</summary>
public sealed class HtmlExportFormatter : ExportFormatterBase
{
    private const string Style = """
        :root{color-scheme:light dark;--bg:#fbfbfa;--text:#1f1f1d;--muted:#6b6a65;--line:#e4e3df}
        @media (prefers-color-scheme: dark){:root{--bg:#1b1b1a;--text:#e6e5e1;--muted:#a3a29c;--line:#3a3a37}}
        *{box-sizing:border-box}
        body{margin:0 auto;padding:2.5rem 1.25rem 4rem;max-width:52rem;background:var(--bg);color:var(--text);
          font:15px/1.55 Inter,system-ui,-apple-system,"Segoe UI",sans-serif;overflow-wrap:break-word}
        h1{font-size:1.75rem;line-height:1.25;margin:0 0 .25rem}
        h2{font-size:1.3rem;line-height:1.3;margin:0 0 .15rem}
        h3{font-size:1rem;margin:2rem 0 .5rem}
        h4{font-size:.85rem;font-weight:600;color:var(--muted);margin:0 0 .35rem}
        .meta,.kind,figcaption{color:var(--muted);font-size:.85rem;margin:0}
        nav{margin-top:2rem}nav h2{font-size:1rem}nav ul{columns:16rem;list-style:none;padding:0;margin:.5rem 0 0}nav a{color:inherit}
        section{margin-top:3rem}
        section>h2,header.habit h1{border-left:4px solid var(--habit);padding-left:.6rem}
        .facts{display:grid;grid-template-columns:repeat(auto-fit,minmax(11rem,1fr));gap:.9rem 1.5rem;margin:1.25rem 0 0}
        .facts div{margin:0}.facts dt{color:var(--muted);font-size:.8rem}.facts dd{margin:0;font-weight:600}
        .map{margin:1.5rem 0 0;overflow-x:auto}.map svg{max-width:100%;height:auto;color:var(--muted)}
        .scroll{overflow-x:auto;margin-top:1.75rem}
        table{border-collapse:collapse;width:100%;font-size:.87rem;font-variant-numeric:tabular-nums}
        caption{text-align:left;font-weight:600;font-size:1rem;padding-bottom:.5rem}
        th{text-align:left;font-weight:600;color:var(--muted);border-bottom:1px solid var(--line)}
        th,td{padding:.35rem .9rem .35rem 0;vertical-align:top}td{border-top:1px solid var(--line)}tr.more td{border-top:0}
        article{margin:0 0 2rem;font-family:"Source Serif 4",Georgia,"Noto Serif",serif;font-size:1.06rem;line-height:1.6}
        article h4{font-family:Inter,system-ui,sans-serif}article p,article ul,article ol,article blockquote{margin:0 0 .7rem}
        article h5,article h6{font-size:1.15rem;margin:1rem 0 .35rem}article h6{font-size:1.05rem}
        blockquote{border-left:3px solid var(--line);padding-left:.8rem;color:var(--muted)}
        figure{margin:.7rem 0}figure img{max-width:100%;max-height:32rem;border-radius:6px}
        .tag,.tags,.missing{color:var(--muted)}.tags{font-family:Inter,system-ui,sans-serif;font-size:.85rem}
        @media print{body{max-width:none;padding:0;font-size:11px}h2,h3,h4,caption{break-after:avoid}tr,figure,.facts,.map{break-inside:avoid}}
        """;

    public override ExportFormat Format => ExportFormat.Html;

    public override ExportOutput Write(ExportModel model)
    {
        var r = Reading(model);
        var one = model.Subject == ExportSubject.SingleHabit && r.Habits.Count == 1;
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html>\n<html lang=\"").Append(E(r.Language)).Append("\">\n<head>\n<meta charset=\"utf-8\">\n")
          .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n")
          // Niente rete, mai: aprire il proprio diario non deve chiamare nessuno.
          .Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:; style-src 'unsafe-inline'\">\n")
          .Append("<title>").Append(E(r.Title)).Append("</title>\n<style>\n").Append(Style).Append("\n</style>\n</head>\n<body>\n");

        if (one) sb.Append("<header class=\"habit\"").Append(Accent(r.Habits[0])).Append("><h1>").Append(E(r.Title)).Append("</h1>");
        else sb.Append("<header><h1>").Append(E(r.Title)).Append("</h1>");
        sb.Append("<p class=\"meta\">").Append(E(r.Period)).Append("<br>").Append(E(r.Generated)).Append("</p></header>\n");

        if (r.Habits.Count > 1)
        {
            sb.Append("<nav><h2>").Append(E(r.Contents)).Append("</h2><ul>");
            for (var i = 0; i < r.Habits.Count; i++)
                sb.Append(CultureInfo.InvariantCulture, $"<li><a href=\"#h{i + 1}\">").Append(E(r.Habits[i].Name)).Append("</a></li>");
            sb.Append("</ul></nav>\n");
        }

        for (var i = 0; i < r.Habits.Count; i++) Habit(sb, r, r.Habits[i], i + 1, one);
        sb.Append("</body>\n</html>\n");
        return ExportOutput.Single(Encoding.UTF8.GetBytes(sb.ToString()));
    }

    private static string Accent(ExportReadingHabit h) => $" style=\"--habit:{Color(h.ColorHex)}\"";

    private static void Habit(StringBuilder sb, ExportReading r, ExportReadingHabit h, int index, bool one)
    {
        sb.Append(CultureInfo.InvariantCulture, $"<section id=\"h{index}\"").Append(Accent(h)).Append('>');
        if (!one) sb.Append("<h2>").Append(E(h.Name)).Append("</h2>");
        sb.Append("<p class=\"kind\">").Append(E(h.Kind)).Append("</p>");
        if (h.Description is { } description) sb.Append("<p>").Append(Lines(description)).Append("</p>");
        if (h.Empty is { } empty) sb.Append("<p>").Append(E(empty)).Append("</p>");

        if (h.Facts.Count > 0)
        {
            sb.Append("<dl class=\"facts\">");
            foreach (var f in h.Facts) sb.Append("<div><dt>").Append(E(f.Label)).Append("</dt><dd>").Append(E(f.Value)).Append("</dd></div>");
            sb.Append("</dl>");
        }
        if (h.Map is { } map)
            sb.Append("<figure class=\"map\">").Append(Draw(map, h.ColorHex, "currentColor", "inherit"))
              .Append("<figcaption>").Append(E(map.Caption)).Append("</figcaption></figure>");
        if (h.Records is { } table) Table(sb, table);

        if (h.Entries.Count > 0)
        {
            if (h.EntriesTitle is { } title) sb.Append("<h3>").Append(E(title)).Append("</h3>");
            foreach (var e in h.Entries) Entry(sb, r, e);
        }
        sb.Append("</section>\n");
    }

    private static void Table(StringBuilder sb, ExportTable table)
    {
        sb.Append("<div class=\"scroll\"><table><caption>").Append(E(table.Title)).Append("</caption><thead><tr>");
        foreach (var h in table.Headers) sb.Append("<th scope=\"col\">").Append(E(h)).Append("</th>");
        sb.Append("</tr></thead><tbody>\n");
        foreach (var row in table.Rows)
        {
            // Le serie dopo la prima continuano la stessa registrazione: niente riga sopra.
            sb.Append(row.Count > 0 && row[0].Length == 0 ? "<tr class=\"more\">" : "<tr>");
            foreach (var cell in row) sb.Append("<td>").Append(Lines(cell)).Append("</td>");
            sb.Append("</tr>\n");
        }
        sb.Append("</tbody></table></div>");
    }

    private static void Entry(StringBuilder sb, ExportReading r, ExportEntry entry)
    {
        sb.Append("\n<article><h4>").Append(E(entry.When)).Append("</h4>");
        if (entry.Tags.Count > 0) sb.Append("<p class=\"tags\">").Append(E(string.Join(" ", entry.Tags.Select(t => "#" + t)))).Append("</p>");
        foreach (var b in EntryBody.Read(entry))
            switch (b.Kind)
            {
                case BodyKind.Heading:
                    var level = b.Level == 1 ? 5 : 6;
                    sb.Append(CultureInfo.InvariantCulture, $"<h{level}>").Append(Runs(b.Lines[0])).Append(CultureInfo.InvariantCulture, $"</h{level}>");
                    break;
                case BodyKind.Bullets:
                    sb.Append("<ul>");
                    foreach (var l in b.Lines) sb.Append("<li>").Append(Runs(l)).Append("</li>");
                    sb.Append("</ul>");
                    break;
                case BodyKind.Numbers:
                    sb.Append("<ol>");
                    foreach (var l in b.Lines) sb.Append(CultureInfo.InvariantCulture, $"<li value=\"{l.Number}\">").Append(Runs(l)).Append("</li>");
                    sb.Append("</ol>");
                    break;
                case BodyKind.Quote:
                    sb.Append("<blockquote>").AppendJoin("<br>", b.Lines.Select(Runs)).Append("</blockquote>");
                    break;
                case BodyKind.Photo when b.Photo is { Content: { } bytes } photo:
                    sb.Append("<figure><img src=\"data:").Append(E(photo.MimeType)).Append(";base64,").Append(Convert.ToBase64String(bytes))
                      .Append("\" alt=\"").Append(E(photo.Filename)).Append("\"></figure>");
                    break;
                case BodyKind.Photo:
                    sb.Append("<p class=\"missing\">").Append(E(Missing(r, b.PhotoName))).Append("</p>");
                    break;
                default:
                    sb.Append("<p>").AppendJoin("<br>", b.Lines.Select(Runs)).Append("</p>");
                    break;
            }
        sb.Append("</article>");
    }

    private static string Runs(BodyLine line)
    {
        var sb = new StringBuilder();
        foreach (var run in line.Runs)
        {
            var text = E(run.Text);
            if (run.IsTag) text = $"<span class=\"tag\">{text}</span>";
            if (run.Italic) text = $"<em>{text}</em>";
            if (run.Bold) text = $"<strong>{text}</strong>";
            sb.Append(text);
        }
        return sb.ToString().Trim();
    }

    private static string Lines(string text) => string.Join("<br>", DiaryText.Lines(text).Select(E));
}
