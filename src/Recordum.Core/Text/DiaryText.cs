using System.Text;

namespace Recordum.Core.Text;

/// <summary>Un tratto di una riga del diario con un solo aspetto, senza i segni che lo dicevano. Una foto è un tratto a
/// sé, e il testo è il nome che ha nel riferimento.</summary>
public readonly record struct DiaryRun(string Text, bool Bold = false, bool Italic = false, bool IsTag = false, Guid? Photo = null);

/// <summary>Il testo del diario per chi non è l'editor: a tratti con lo stesso aspetto, o senza segni. Legge con
/// <see cref="DiaryLineScanner"/>, quindi rende grassetto ciò che l'editor rende grassetto, e nient'altro.</summary>
public static class DiaryText
{
    public static IReadOnlyList<DiaryRun> Runs(string line) => Runs(line, DiaryLineScanner.Scan(line));

    /// <summary>I tratti dopo il segno d'apertura della riga (titolo, elenco, citazione): quello lo dice <paramref name="scan"/>.</summary>
    public static IReadOnlyList<DiaryRun> Runs(string line, DiaryLine scan)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(scan);
        var marks = scan.Markers.Where(m => m.Start >= scan.MarkerLength).ToList();
        var cuts = new SortedSet<int> { scan.MarkerLength, line.Length };
        foreach (var s in scan.Spans) { cuts.Add(s.Start); cuts.Add(s.End); }
        foreach (var (start, length) in scan.Tags) { cuts.Add(start); cuts.Add(start + length); }
        foreach (var m in marks) { cuts.Add(m.Start); cuts.Add(m.Start + m.Length); }

        var runs = new List<DiaryRun>();
        var from = scan.MarkerLength;
        foreach (var to in cuts.Where(c => c > scan.MarkerLength))
        {
            var mark = marks.FirstOrDefault(m => m.Start <= from && to <= m.Start + m.Length);
            if (mark is { Length: > 0, Kind: DiaryMarkerKind.Photo }) runs.Add(new DiaryRun(PhotoName(line, mark), Photo: mark.PhotoId));
            else if (mark.Length == 0)
                runs.Add(new DiaryRun(line[from..to],
                    scan.Spans.Any(s => s.IsBold && s.Start <= from && to <= s.End),
                    scan.Spans.Any(s => !s.IsBold && s.Start <= from && to <= s.End),
                    scan.Tags.Any(t => t.Start <= from && to <= t.Start + t.Length)));
            from = to;
        }
        return runs;
    }

    /// <summary>«![nome](photo:…)» → «nome».</summary>
    private static string PhotoName(string line, DiaryMarker mark)
        => line.Substring(mark.Start + 2, line.IndexOf("](", mark.Start, StringComparison.Ordinal) - mark.Start - 2);

    /// <summary>Le righe del testo, senza differenze fra «\r\n» e «\n».</summary>
    public static string[] Lines(string body)
    {
        ArgumentNullException.ThrowIfNull(body);
        return body.ReplaceLineEndings("\n").Split('\n');
    }

    /// <summary>Quante parole conta chi legge: non sono parole i segni, i numeri di un elenco, le foto, una lineetta sola.</summary>
    public static int WordCount(string body)
    {
        var count = 0;
        foreach (var line in Lines(body))
        {
            var text = string.Concat(Runs(line).Select(r => r.Photo is null ? r.Text : " "));
            count += text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Count(w => w.Any(char.IsLetterOrDigit));
        }
        return count;
    }

    /// <summary>Il testo senza segni, per dove non si può dare un aspetto (una cella, un'anteprima).</summary>
    public static string Plain(string body, Func<Guid, string> photo)
    {
        ArgumentNullException.ThrowIfNull(photo);
        var sb = new StringBuilder();
        foreach (var line in Lines(body))
        {
            if (sb.Length > 0) sb.Append('\n');
            var scan = DiaryLineScanner.Scan(line);
            if (scan.Block == DiaryBlock.Bullet) sb.Append("• ");
            if (scan.Block == DiaryBlock.Numbered) sb.Append(scan.Level).Append(". ");
            foreach (var run in Runs(line, scan)) sb.Append(run.Photo is { } id ? photo(id) : run.Text);
        }
        return sb.ToString().Trim();
    }
}
