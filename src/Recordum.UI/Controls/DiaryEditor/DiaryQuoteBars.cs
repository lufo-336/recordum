using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Rendering;
using Recordum.Core.Text;

namespace Recordum.UI.Controls;

/// <summary>La barra a sinistra delle citazioni, nel margine dell'editor: alta quanto la citazione anche quando va a capo. Il
/// testo non rientra, perché le righe a capo tornerebbero comunque al margine (misurato: il <c>TextFormatter</c> di Avalonia
/// 12.1 ignora <c>Indent</c>, e con lui <c>WordWrapIndentation</c> di AvaloniaEdit).</summary>
internal sealed class DiaryQuoteBars(Func<int> caretLine, Func<string, IBrush?> brush) : IBackgroundRenderer
{
    // Dentro i 10 px di margine dell'editor (DiaryEditor.axaml), a sinistra del testo.
    private const double Left = -9, Thickness = 3;

    public KnownLayer Layer => KnownLayer.Background;

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        if (!textView.VisualLinesValid || brush("Brush.TextMuted") is not { } color) return;
        foreach (var bar in Of(textView, caretLine()))
            drawingContext.DrawRectangle(color, null, new RoundedRect(bar.Translate(-textView.ScrollOffset), Thickness / 2));
    }

    /// <summary>Le barre delle righe in vista, nelle coordinate del testo: righe di citazione di seguito sono una barra sola.
    /// La riga del cursore è grezza e non ne ha.</summary>
    internal static List<Rect> Of(TextView view, int caretLine)
    {
        var bars = new List<Rect>();
        var previous = -1;
        foreach (var line in view.VisualLines)
        {
            var source = line.FirstDocumentLine;
            if (source.LineNumber == caretLine || DiaryLineScanner.Scan(line.Document.GetText(source)).Block != DiaryBlock.Quote) continue;
            var bar = new Rect(Left, line.VisualTop, Thickness, line.Height);
            if (previous == source.LineNumber - 1) bars[^1] = bars[^1].Union(bar);
            else bars.Add(bar);
            previous = source.LineNumber;
        }
        return bars;
    }
}
