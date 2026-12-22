using System.Globalization;
using System.Text;
using Recordum.Core.Text;

namespace Recordum.Presentation.ViewModels.HabitScreen.Journal;

/// <summary>Risultato di una modifica testuale della barra Markdown: nuovo testo e nuova selezione.</summary>
public readonly record struct TextEditResult(string Text, int SelectionStart, int SelectionLength);

/// <summary>Operazioni pure della barra di formattazione Markdown del diario (titoli, grassetto, corsivo, elenchi, citazione, #tag).</summary>
public static class MarkdownToolbarEditor
{
    private const string HeadingPrefix = "# ";
    private const string BulletPrefix = "- ";
    private const string BoldMarker = "**";
    private const string ItalicMarker = "*";

    /// <summary>Aggiunge <c># </c> a inizio riga sulle righe toccate dal cursore o dalla selezione; se tutte hanno già un titolo (<c>#</c>…<c>######</c> + spazio), lo toglie.</summary>
    public static TextEditResult ToggleHeading(string? text, int selStart, int selLength)
        => ToggleLinePrefix(text, selStart, selLength, HeadingPrefix, MatchHeadingPrefixLength);

    /// <summary>Avvolge la selezione in <c>**…**</c> (o inserisce <c>****</c> col cursore in mezzo); se già in grassetto, toglie i marcatori.</summary>
    public static TextEditResult ToggleBold(string? text, int selStart, int selLength)
    {
        text ??= string.Empty;
        var (start, length) = ClampSelection(text, selStart, selLength);
        var end = start + length;

        var leftStars = CountStarsLeft(text, start);
        var rightStars = CountStarsRight(text, end);

        if (length == 0)
        {
            if (leftStars >= 2 && rightStars >= 2)
                return RemoveOutsideMarkers(text, start, 0, BoldMarker.Length);

            return InsertEmptyPair(text, start, BoldMarker);
        }

        if (leftStars >= 2
            && rightStars >= 2
            && !text.AsSpan(start, length).Contains(BoldMarker, StringComparison.Ordinal))
        {
            return RemoveOutsideMarkers(text, start, length, BoldMarker.Length);
        }

        var selected = text.AsSpan(start, length);
        if (length >= 4
            && selected.StartsWith(BoldMarker, StringComparison.Ordinal)
            && selected.EndsWith(BoldMarker, StringComparison.Ordinal)
            && !selected[2..^2].Contains(BoldMarker, StringComparison.Ordinal))
        {
            return RemoveInsideMarkers(text, start, length, BoldMarker.Length);
        }

        return WrapSelection(text, start, length, BoldMarker);
    }

    /// <summary>Avvolge la selezione in <c>*…*</c> (o inserisce <c>**</c> col cursore in mezzo); se già in corsivo, toglie i marcatori senza scambiare il grassetto <c>**</c> per corsivo.</summary>
    public static TextEditResult ToggleItalic(string? text, int selStart, int selLength)
    {
        text ??= string.Empty;
        var (start, length) = ClampSelection(text, selStart, selLength);
        var end = start + length;

        var leftStars = CountStarsLeft(text, start);
        var rightStars = CountStarsRight(text, end);

        if (length == 0)
        {
            if (leftStars % 2 == 1 && rightStars % 2 == 1)
                return RemoveOutsideMarkers(text, start, 0, ItalicMarker.Length);

            return InsertEmptyPair(text, start, ItalicMarker);
        }

        if (leftStars % 2 == 1
            && rightStars % 2 == 1
            && (text[start] != '*' || (length >= 2 && text[start + 1] == '*'))
            && !HasStandaloneSingleStar(text.AsSpan(start, length)))
        {
            return RemoveOutsideMarkers(text, start, length, ItalicMarker.Length);
        }

        var selected = text.AsSpan(start, length);
        if (length >= 2
            && (start == 0 || text[start - 1] != '*')
            && (end == text.Length || text[end] != '*'))
        {
            var innerLeadStars = CountStarsRight(selected, 0);
            var innerTrailStars = CountStarsLeft(selected, selected.Length);
            if (innerLeadStars % 2 == 1
                && innerTrailStars % 2 == 1
                && innerLeadStars + innerTrailStars <= length
                && !HasStandaloneSingleStar(selected[1..^1]))
            {
                return RemoveInsideMarkers(text, start, length, ItalicMarker.Length);
            }
        }

        return WrapSelection(text, start, length, ItalicMarker);
    }

    /// <summary>Aggiunge <c>- </c> sulle righe toccate dalla selezione lasciando vuote eventuali righe vuote in una selezione multi-riga; se tutte lo hanno già, lo toglie da tutte.</summary>
    public static TextEditResult ToggleBulletList(string? text, int selStart, int selLength)
        => ToggleLinePrefix(text, selStart, selLength, BulletPrefix, MatchBulletPrefixLength);

    // ---- La barra del computer ha un pulsante per ogni segno di riga: uno solo per riga, e un altro pulsante lo cambia. ----

    /// <summary>Titolo di livello <paramref name="level"/> (1–3) sulle righe toccate; se lo sono già tutte, tornano testo.</summary>
    public static TextEditResult ToggleHeadingLevel(string? text, int selStart, int selLength, int level)
        => ToggleBlock(text, selStart, selLength, line => line.Block == DiaryBlock.Heading && line.Level == level, _ => new string('#', level) + " ");

    /// <summary>Elenco puntato sulle righe toccate; se lo sono già tutte, tornano testo.</summary>
    public static TextEditResult ToggleBullets(string? text, int selStart, int selLength)
        => ToggleBlock(text, selStart, selLength, line => line.Block == DiaryBlock.Bullet, _ => BulletPrefix);

    /// <summary>Elenco numerato sulle righe toccate, contando dalla riga sopra se è numerata; se lo sono già tutte, tornano testo.</summary>
    public static TextEditResult ToggleNumberedList(string? text, int selStart, int selLength)
        => ToggleBlock(text, selStart, selLength, line => line.Block == DiaryBlock.Numbered,
            number => number.ToString(CultureInfo.InvariantCulture) + ". ");

    /// <summary>Citazione sulle righe toccate; se lo sono già tutte, tornano testo.</summary>
    public static TextEditResult ToggleQuote(string? text, int selStart, int selLength)
        => ToggleBlock(text, selStart, selLength, line => line.Block == DiaryBlock.Quote, _ => "> ");

    private static TextEditResult ToggleBlock(string? text, int selStart, int selLength, Func<DiaryLine, bool> has, Func<int, string> mark)
    {
        text ??= string.Empty;
        var (start, length) = ClampSelection(text, selStart, selLength);
        var lines = SplitLines(text);
        var (firstLine, lastLine) = FindTouchedLineRange(lines, start, length, start + length);
        DiaryLine Scan(int i) => DiaryLineScanner.Scan(text.Substring(lines[i].Start, lines[i].Length));

        var touched = SelectTargetLines(text, lines, firstLine, lastLine).ConvertAll(i => (lines[i].Start, Line: Scan(i)));
        var remove = touched.TrueForAll(t => has(t.Line));
        var above = firstLine > 0 ? Scan(firstLine - 1) : null;
        var number = above is { Block: DiaryBlock.Numbered } ? above.Level : 0;
        return Apply(text, start, start + length,
            touched.ConvertAll(t => new LineEdit(t.Start, t.Line.MarkerLength, remove ? string.Empty : mark(++number))));
    }

    /// <summary>Inserisce <c>#</c> al cursore (sostituendo l'eventuale selezione), preceduto da uno spazio se il carattere prima non è spazio, a capo o inizio testo.</summary>
    public static TextEditResult InsertHash(string? text, int selStart, int selLength)
    {
        text ??= string.Empty;
        var (start, length) = ClampSelection(text, selStart, selLength);
        var needsSpace = start > 0 && !char.IsWhiteSpace(text[start - 1]);
        var insertion = needsSpace ? " #" : "#";
        var newText = string.Concat(text.AsSpan(0, start), insertion, text.AsSpan(start + length));
        return new TextEditResult(newText, start + insertion.Length, 0);
    }

    private static TextEditResult InsertEmptyPair(string text, int start, string marker)
    {
        var newText = string.Concat(text.AsSpan(0, start), marker, marker, text.AsSpan(start));
        return new TextEditResult(newText, start + marker.Length, 0);
    }

    private static TextEditResult WrapSelection(string text, int start, int length, string marker)
    {
        var end = start + length;
        var newText = text[..start] + marker + text.Substring(start, length) + marker + text[end..];
        return new TextEditResult(newText, start + marker.Length, length);
    }

    private static TextEditResult RemoveOutsideMarkers(string text, int start, int length, int markerLength)
    {
        var end = start + length;
        var newText = string.Concat(
            text.AsSpan(0, start - markerLength),
            text.AsSpan(start, length),
            text.AsSpan(end + markerLength));
        return new TextEditResult(newText, start - markerLength, length);
    }

    private static TextEditResult RemoveInsideMarkers(string text, int start, int length, int markerLength)
    {
        var end = start + length;
        var innerStart = start + markerLength;
        var innerLength = length - (2 * markerLength);
        var newText = string.Concat(
            text.AsSpan(0, start),
            text.AsSpan(innerStart, innerLength),
            text.AsSpan(end));
        return new TextEditResult(newText, start, innerLength);
    }

    private static (int Start, int Length) ClampSelection(string text, int selStart, int selLength)
    {
        var start = Math.Clamp(selStart, 0, text.Length);
        var length = Math.Clamp(selLength, 0, text.Length - start);
        var end = start + length;

        if (start > 0 && start < text.Length && text[start - 1] == '\r' && text[start] == '\n')
            start--;
        if (end > 0 && end < text.Length && text[end - 1] == '\r' && text[end] == '\n')
            end--;

        if (end < start)
            end = start;

        return (start, end - start);
    }

    private static int CountStarsLeft(ReadOnlySpan<char> text, int index)
    {
        var count = 0;
        while (index - count - 1 >= 0 && text[index - count - 1] == '*')
            count++;
        return count;
    }

    private static int CountStarsRight(ReadOnlySpan<char> text, int index)
    {
        var count = 0;
        while (index + count < text.Length && text[index + count] == '*')
            count++;
        return count;
    }

    private static bool HasStandaloneSingleStar(ReadOnlySpan<char> span)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] != '*')
                continue;
            var prevStar = i > 0 && span[i - 1] == '*';
            var nextStar = i + 1 < span.Length && span[i + 1] == '*';
            if (!prevStar && !nextStar)
                return true;
        }
        return false;
    }

    private static int MatchHeadingPrefixLength(ReadOnlySpan<char> line)
    {
        var hashes = 0;
        while (hashes < line.Length && hashes < 6 && line[hashes] == '#')
            hashes++;
        return hashes is >= 1 and <= 6 && hashes < line.Length && line[hashes] == ' '
            ? hashes + 1
            : 0;
    }

    private static int MatchBulletPrefixLength(ReadOnlySpan<char> line)
        => line.StartsWith(BulletPrefix, StringComparison.Ordinal) ? BulletPrefix.Length : 0;

    private delegate int PrefixMatcher(ReadOnlySpan<char> line);

    private readonly record struct LineSpan(int Start, int Length, int NextStart);

    private readonly record struct LineEdit(int EditPos, int Removed, string Added);

    private static TextEditResult ToggleLinePrefix(
        string? text,
        int selStart,
        int selLength,
        string addPrefix,
        PrefixMatcher matchPrefixLength)
    {
        text ??= string.Empty;
        var (start, length) = ClampSelection(text, selStart, selLength);
        var end = start + length;

        var lines = SplitLines(text);
        var (firstLine, lastLine) = FindTouchedLineRange(lines, start, length, end);

        var targetLines = SelectTargetLines(text, lines, firstLine, lastLine);
        var removeAll = targetLines.TrueForAll(idx =>
            matchPrefixLength(text.AsSpan(lines[idx].Start, lines[idx].Length)) > 0);

        var edits = new List<LineEdit>(targetLines.Count);
        foreach (var idx in targetLines)
        {
            var line = lines[idx];
            var existing = matchPrefixLength(text.AsSpan(line.Start, line.Length));
            if (removeAll)
            {
                if (existing > 0)
                    edits.Add(new LineEdit(line.Start, existing, string.Empty));
            }
            else if (existing == 0)
            {
                edits.Add(new LineEdit(line.Start, 0, addPrefix));
            }
        }

        return Apply(text, start, end, edits);
    }

    private static TextEditResult Apply(string text, int start, int end, List<LineEdit> edits)
    {
        var sb = new StringBuilder(text.Length + edits.Sum(e => e.Added.Length));
        var cursor = 0;
        foreach (var edit in edits)
        {
            if (edit.EditPos > cursor)
                sb.Append(text.AsSpan(cursor, edit.EditPos - cursor));
            sb.Append(edit.Added);
            cursor = edit.EditPos + edit.Removed;
        }
        if (cursor < text.Length)
            sb.Append(text.AsSpan(cursor));

        var newStart = TransformIndex(start, edits);
        var newEnd = TransformIndex(end, edits);
        return new TextEditResult(sb.ToString(), newStart, newEnd - newStart);
    }

    private static List<LineSpan> SplitLines(string text)
    {
        var lines = new List<LineSpan>();
        var lineStart = 0;
        var i = 0;
        while (i < text.Length)
        {
            if (text[i] == '\r')
            {
                var next = i + 1 < text.Length && text[i + 1] == '\n' ? i + 2 : i + 1;
                lines.Add(new LineSpan(lineStart, i - lineStart, next));
                lineStart = next;
                i = next;
            }
            else if (text[i] == '\n')
            {
                var next = i + 1;
                lines.Add(new LineSpan(lineStart, i - lineStart, next));
                lineStart = next;
                i = next;
            }
            else
            {
                i++;
            }
        }
        lines.Add(new LineSpan(lineStart, text.Length - lineStart, text.Length));
        return lines;
    }

    private static (int First, int Last) FindTouchedLineRange(
        List<LineSpan> lines, int start, int length, int end)
    {
        if (length == 0)
        {
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                if (start >= line.Start && start <= line.Start + line.Length)
                    return (i, i);
            }
            return (lines.Count - 1, lines.Count - 1);
        }

        var first = -1;
        var last = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (start < line.NextStart && end > line.Start)
            {
                if (first < 0)
                    first = i;
                last = i;
            }
        }
        return first < 0 ? (0, 0) : (first, last);
    }

    private static List<int> SelectTargetLines(string text, List<LineSpan> lines, int firstLine, int lastLine)
    {
        if (firstLine == lastLine)
            return [firstLine];

        var nonBlank = new List<int>(lastLine - firstLine + 1);
        var all = new List<int>(lastLine - firstLine + 1);
        for (var i = firstLine; i <= lastLine; i++)
        {
            all.Add(i);
            var line = lines[i];
            if (!text.AsSpan(line.Start, line.Length).IsWhiteSpace())
                nonBlank.Add(i);
        }
        return nonBlank.Count > 0 ? nonBlank : all;
    }

    private static int TransformIndex(int pos, List<LineEdit> edits)
    {
        var delta = 0;
        foreach (var edit in edits)
        {
            if (pos < edit.EditPos)
                break;
            if (pos >= edit.EditPos + edit.Removed)
                delta += edit.Added.Length - edit.Removed;
            else
                delta += edit.Added.Length - (pos - edit.EditPos);
        }
        return pos + delta;
    }
}
