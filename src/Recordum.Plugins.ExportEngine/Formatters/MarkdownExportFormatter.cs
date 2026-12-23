using System.Text;
using System.Text.RegularExpressions;
using Recordum.Core.Enums;
using Recordum.Core.Text;
using Recordum.Plugins.Contracts.Export;

namespace Recordum.Plugins.ExportEngine.Formatters;

/// <summary>Testo che resta leggibile senza nessun programma, e che gli editor di appunti aprono così com'è. Le voci sono
/// quelle dell'utente, parola per parola; le foto sono file accanto al documento.</summary>
public sealed partial class MarkdownExportFormatter : ExportFormatterBase
{
    public override ExportFormat Format => ExportFormat.Markdown;

    public override ExportOutput Write(ExportModel model)
    {
        var r = Reading(model);
        var one = model.Subject == ExportSubject.SingleHabit && r.Habits.Count == 1;
        var sb = new StringBuilder();
        var files = new List<ExportFile>();

        sb.Append("# ").Append(Name(r.Title)).Append("\n\n");
        if (one) About(sb, r.Habits[0]);
        sb.Append('*').Append(Name(r.Period)).Append(" · ").Append(Name(r.Generated)).Append("*\n\n");
        foreach (var h in r.Habits)
        {
            if (!one)
            {
                sb.Append("## ").Append(Name(h.Name)).Append("\n\n");
                About(sb, h);
            }
            Habit(sb, r, h, one ? "##" : "###", files);
        }
        return new ExportOutput(Encoding.UTF8.GetBytes(sb.ToString().TrimEnd('\n') + "\n"), files);
    }

    private static void About(StringBuilder sb, ExportReadingHabit h)
    {
        sb.Append(Name(h.Kind)).Append("\n\n");
        if (h.Description is { } description) sb.Append(Breaks(description.Trim())).Append("\n\n");
    }

    private static void Habit(StringBuilder sb, ExportReading r, ExportReadingHabit h, string heading, List<ExportFile> files)
    {
        if (h.Empty is { } empty) sb.Append(empty).Append("\n\n");
        foreach (var f in h.Facts) sb.Append("- **").Append(Name(f.Label)).Append("**: ").Append(Name(f.Value)).Append('\n');
        if (h.Facts.Count > 0) sb.Append('\n');

        if (h.Records is { } table)
        {
            sb.Append(heading).Append(' ').Append(Name(table.Title)).Append("\n\n");
            Row(sb, table.Headers.Select(Name));
            Row(sb, table.Headers.Select(_ => "---"));
            foreach (var row in table.Rows) Row(sb, row.Select(Cell));
            sb.Append('\n');
        }

        if (h.Entries.Count == 0) return;
        if (h.EntriesTitle is { } title) sb.Append(heading).Append(' ').Append(Name(title)).Append("\n\n");
        foreach (var e in h.Entries)
        {
            sb.Append(heading).Append("# ").Append(Name(e.When)).Append("\n\n");
            if (e.Tags.Count > 0) sb.AppendJoin(' ', e.Tags.Select(t => "#" + t)).Append("\n\n");
            var placed = PhotoRefs.Find(e.BodyMd).Select(p => p.Id).ToHashSet();
            var body = PhotoRefs.Replace(e.BodyMd, p => Photo(r, e.Attachments.FirstOrDefault(a => a.Id == p.Id), files));
            sb.Append(Breaks(body.Trim())).Append("\n\n");
            foreach (var photo in e.Attachments.Where(a => !placed.Contains(a.Id) && a.Content is { Length: > 0 }))
                sb.Append(Photo(r, photo, files)).Append("\n\n");
        }
    }

    private static void Row(StringBuilder sb, IEnumerable<string> cells) => sb.Append("| ").AppendJoin(" | ", cells).Append(" |\n");

    /// <summary>Il collegamento alla foto, che chi ospita scrive accanto; senza byte resta scritto che manca, mai un
    /// collegamento rotto o un file vuoto.</summary>
    private static string Photo(ExportReading r, ExportAttachmentRef? photo, List<ExportFile> files)
    {
        if (photo?.Content is not { Length: > 0 } bytes) return Missing(r, photo?.Filename ?? "");
        if (files.TrueForAll(f => f.RelativePath != photo.RelativePath)) files.Add(new ExportFile(photo.RelativePath, bytes));
        return "![" + photo.Filename.Replace("]", "", StringComparison.Ordinal) + "](" + photo.RelativePath + ")";
    }

    /// <summary>Due spazi in fondo a una riga di testo seguita da un'altra: nell'app l'a capo si vede, e in Markdown senza
    /// quelli molti lettori ne fanno una riga sola.</summary>
    private static string Breaks(string text)
    {
        var lines = DiaryText.Lines(text);
        for (var i = 0; i + 1 < lines.Length; i++)
            if (IsProse(lines[i]) && IsProse(lines[i + 1])) lines[i] = lines[i].TrimEnd() + "  ";
        return string.Join('\n', lines);
    }

    private static bool IsProse(string line) => line.Trim().Length > 0 && DiaryLineScanner.Scan(line).Block is DiaryBlock.Paragraph or DiaryBlock.Quote;

    /// <summary>Un nome dell'utente dentro un titolo: i suoi asterischi restano asterischi.</summary>
    private static string Name(string s) => Marks().Replace(s.ReplaceLineEndings(" "), @"\$0");

    [GeneratedRegex(@"[\\*_`\[\]<>|]")]
    private static partial Regex Marks();

    private static string Cell(string s) => string.Join("<br>", DiaryText.Lines(s).Select(l => l.Replace("|", "\\|", StringComparison.Ordinal)));
}
