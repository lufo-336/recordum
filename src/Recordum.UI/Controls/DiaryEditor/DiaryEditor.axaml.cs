using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Recordum.Core.Text;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;

namespace Recordum.UI.Controls;

/// <summary>
/// L'editor del diario (decisione 9): un solo <c>AvaloniaEdit.TextEditor</c> il cui markdown si rende mentre si
/// scrive (titoli, grassetto, corsivo, elenchi, citazioni, <c>#tag</c>, immagini) tranne sulla riga del cursore,
/// che resta grezza. Ctrl+B / Ctrl+I avvolgono la selezione; Invio su una voce d'elenco ne apre un'altra.
/// <para>Quanto è grande il testo lo dice chi ospita il controllo, con <c>FontSize</c> (ereditato, come per ogni testo) e
/// <see cref="LineSpacing"/>.</para>
/// <para><b>Tastiera dell'host</b> (menu <c>#</c>): chi ospita il controllo si aggancia con
/// <c>editor.AddHandler(KeyDownEvent, handler, RoutingStrategies.Tunnel)</c>. Il tunnel arriva al
/// <see cref="DiaryEditor"/> prima che all'area di testo, dove l'editor gestisce i suoi tasti: un tasto che l'host
/// marca <c>Handled</c> non arriva né alle scorciatoie né all'a capo.</para>
/// </summary>
public partial class DiaryEditor : UserControl
{
    private bool _pushingText;
    private int _caretLine = 1;
    // Una decodifica per id; se cambia il contenuto (un altro array) si decodifica di nuovo. Le bitmap sono del
    // controllo: si liberano quando l'id esce da Photos o il contenuto cambia.
    private readonly Dictionary<Guid, (byte[] Source, Bitmap? Bitmap)> _bitmaps = [];
    // La larghezza offerta al controllo nell'ultima misura. AvaloniaEdit misura un oggetto in linea senza limiti e
    // costruisce le righe durante la misura, prima di qualunque Bounds: il tetto dell'immagine si prende da qui.
    private double _availableWidth = double.PositiveInfinity;

    public static readonly StyledProperty<string> MarkdownProperty =
        AvaloniaProperty.Register<DiaryEditor, string>(nameof(Markdown), string.Empty, defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<DiaryEditor, bool>(nameof(IsReadOnly));

    public static readonly StyledProperty<IReadOnlyDictionary<Guid, byte[]?>?> PhotosProperty =
        AvaloniaProperty.Register<DiaryEditor, IReadOnlyDictionary<Guid, byte[]?>?>(nameof(Photos));

    /// <summary>L'interlinea in multipli della misura del testo (1,6 su 16 px = 25,6 px); 0 = quella del carattere.</summary>
    public static readonly StyledProperty<double> LineSpacingProperty =
        AvaloniaProperty.Register<DiaryEditor, double>(nameof(LineSpacing));

    /// <summary>Che cosa dire sulla prima riga finché non c'è niente di scritto.</summary>
    public static readonly StyledProperty<string?> PlaceholderProperty =
        AvaloniaProperty.Register<DiaryEditor, string?>(nameof(Placeholder));

    public double LineSpacing
    {
        get => GetValue(LineSpacingProperty);
        set => SetValue(LineSpacingProperty, value);
    }

    public string? Placeholder
    {
        get => GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    public string Markdown
    {
        get => GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    /// <summary>Sola lettura: nessuna riga del cursore, tutto il testo è reso.</summary>
    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    /// <summary>Le miniature per id. Un id assente è "foto non salvata"; un id con contenuto null (o illeggibile) è
    /// "foto non disponibile".</summary>
    public IReadOnlyDictionary<Guid, byte[]?>? Photos
    {
        get => GetValue(PhotosProperty);
        set => SetValue(PhotosProperty, value);
    }

    public int CaretOffset
    {
        get => Editor.CaretOffset;
        set => Editor.CaretOffset = Math.Clamp(value, 0, Editor.Document.TextLength);
    }

    /// <summary>AvaloniaEdit nasce per il codice: ha un pannello di ricerca suo, in inglese, che si prende anche Esc, e Ctrl+D che
    /// cancella la riga, qui un paragrafo intero.</summary>
    private void DropCodeEditorKeys()
    {
        // Il pannello nasce col modello del controllo.
        Editor.TemplateApplied += (_, _) => Editor.SearchPanel?.Uninstall();
        var commands = Editor.TextArea.DefaultInputHandler.Editing.CommandBindings;
        foreach (var binding in commands.Where(b => b.Command == AvaloniaEditCommands.DeleteLine).ToList()) commands.Remove(binding);
        // Senza selezione Ctrl+X porterebbe via la riga del cursore, cioè il paragrafo.
        Editor.Options.CutCopyWholeLine = false;
    }

    /// <summary>Il cursore nel testo, dov'era.</summary>
    public void TakeFocus() => Editor.TextArea.Focus();

    /// <summary>Il testo o il cursore sono cambiati (per digitazione, per <see cref="ReplaceText"/> o per binding).</summary>
    public event EventHandler? TextOrCaretChanged;

    static DiaryEditor()
    {
        MarkdownProperty.Changed.AddClassHandler<DiaryEditor>((c, e) => c.PushToEditor((string?)e.NewValue ?? string.Empty));
        IsReadOnlyProperty.Changed.AddClassHandler<DiaryEditor>((c, e) =>
        {
            c.Editor.IsReadOnly = e.NewValue is true;
            c.Editor.TextArea.TextView.Redraw();
        });
        PhotosProperty.Changed.AddClassHandler<DiaryEditor>((c, _) =>
        {
            c.PruneBitmaps();
            c.Editor.TextArea.TextView.Redraw();
        });
    }

    public DiaryEditor()
    {
        InitializeComponent();
        DropCodeEditorKeys();
        AddTextMenu();

        var view = Editor.TextArea.TextView;
        view.LineTransformers.Add(new DiaryColorizer(RawLine, Brush, () => FontSize));
        view.ElementGenerators.Add(new DiaryElementGenerator(RawLine, PhotoView));
        view.BackgroundRenderers.Add(new DiaryQuoteBars(RawLine, Brush));
        // La barra delle citazioni sta nel margine, fuori dal riquadro del testo. A tagliare resta l'editor, che il margine lo ha dentro.
        view.ClipToBounds = false;
        Editor.TextArea.ClipToBounds = false;
        ActualThemeVariantChanged += (_, _) => view.Redraw();

        // Il carattere è una risorsa: arriva quando l'editor entra in una finestra, dopo che l'ospite ha detto le misure.
        Editor.PropertyChanged += (_, e) => { if (e.Property == FontFamilyProperty) ApplyTextMetrics(); };

        Editor.TextArea.AddHandler(KeyDownEvent, OnEditorKeyDown, RoutingStrategies.Tunnel);

        Editor.TextArea.GotFocus += (_, _) => RedrawLine(_caretLine);
        Editor.TextArea.LostFocus += (_, _) => RedrawLine(_caretLine);

        Editor.TextArea.Caret.PositionChanged += (_, _) =>
        {
            var newLine = Editor.TextArea.Caret.Line;
            if (newLine != _caretLine)
            {
                var oldLine = _caretLine;
                _caretLine = newLine;
                RedrawLine(oldLine);
                RedrawLine(newLine);
            }
            TextOrCaretChanged?.Invoke(this, EventArgs.Empty);
            BringCaretIntoView();
        };

        Editor.Document.TextChanged += (_, _) =>
        {
            if (!_pushingText) SetCurrentValue(MarkdownProperty, Editor.Document.Text);
            ShowPlaceholder();
            TextOrCaretChanged?.Invoke(this, EventArgs.Empty);
            BringCaretIntoView();
        };
    }

    /// <summary>Il tasto destro: le tre voci che il tema dà a ogni casella di testo (AvaloniaEdit non ne ha). Fuori dalla
    /// selezione il clic sposta anche il cursore, così si incolla dove si è cliccato.</summary>
    private void AddTextMenu()
    {
        var cut = new MenuItem { Header = Strings.Text_Cut, InputGesture = TextBox.CutGesture };
        var copy = new MenuItem { Header = Strings.Text_Copy, InputGesture = TextBox.CopyGesture };
        var paste = new MenuItem { Header = Strings.Text_Paste, InputGesture = TextBox.PasteGesture };
        cut.Click += (_, _) => Editor.Cut();
        copy.Click += (_, _) => Editor.Copy();
        paste.Click += (_, _) => Editor.Paste();
        Editor.ContextFlyout = new MenuFlyout { Items = { cut, copy, paste } };

        // Sull'area di testo, che sta dentro l'editor: gira prima che si apra il menu, e può dire di no.
        Editor.TextArea.ContextRequested += (_, e) =>
        {
            if (e.TryGetPosition(Editor, out var at)) MoveCaretTo(at);
            var selected = Editor.SelectionLength > 0;
            cut.IsVisible = paste.IsVisible = !IsReadOnly;
            cut.IsEnabled = copy.IsEnabled = selected;
            if (IsReadOnly && !selected) e.Handled = true;   // un menu con la sola voce spenta
        };
    }

    private void MoveCaretTo(Point at)
    {
        var offset = Editor.GetPositionFromPoint(at) is { } place
            ? Editor.Document.GetOffset(place.Location)
            : Editor.Document.TextLength;   // sotto l'ultima riga
        if (Editor.SelectionLength > 0 && offset >= Editor.SelectionStart && offset <= Editor.SelectionStart + Editor.SelectionLength) return;
        Editor.TextArea.ClearSelection();
        Editor.CaretOffset = offset;
        Editor.TextArea.Focus();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FontSizeProperty || change.Property == LineSpacingProperty) ApplyTextMetrics();
        else if (change.Property == PlaceholderProperty || change.Property == IsReadOnlyProperty) ShowPlaceholder();
    }

    // LineHeightFactor moltiplica l'altezza naturale del carattere (1,371 per Source Serif 4): l'interlinea chiesta è
    // invece sulla misura del testo, come in un foglio di stile, e si divide per quella.
    private void ApplyTextMetrics()
    {
        if (Editor is null) return;   // durante InitializeComponent
        var natural = FontManager.Current.TryGetGlyphTypeface(new Typeface(Editor.FontFamily), out var glyphs)
            ? (double)glyphs.Metrics.LineSpacing / glyphs.Metrics.DesignEmHeight
            : 1;
        Editor.Options.LineHeightFactor = LineSpacing > 0 ? LineSpacing / natural : 1;
        PlaceholderText.LineHeight = LineSpacing > 0 ? LineSpacing * FontSize : double.NaN;
    }

    private void ShowPlaceholder()
    {
        if (Editor is null) return;
        PlaceholderText.Text = Placeholder;
        PlaceholderText.IsVisible = !IsReadOnly && !string.IsNullOrEmpty(Placeholder) && Editor.Document.TextLength == 0;
    }

    private bool _bringPending;

    // Dentro una lista l'editor cresce col testo e il suo ScrollViewer non scorre mai: il cursore lo deve mostrare chi
    // contiene l'editor. BringIntoView sale dal controllo, quindi raggiunge lo ScrollViewer esterno. Dopo il layout, cosi'
    // la riga nuova c'e' gia'; solo con il fuoco dentro, cosi' un testo dal binding non fa scorrere la colonna.
    internal void BringCaretIntoView()
    {
        if (_bringPending || !IsKeyboardFocusWithin) return;
        _bringPending = true;
        Dispatcher.UIThread.Post(() =>
        {
            _bringPending = false;
            if (CaretBounds() is { } caret) this.BringIntoView(caret.Inflate(new Thickness(0, 4)));
        }, DispatcherPriority.Background);
    }

    /// <summary>Il rettangolo del cursore nelle coordinate del controllo (per ancorare il menu <c>#</c>); null finché
    /// l'editor non ha un layout.</summary>
    public Rect? CaretBounds()
    {
        var view = Editor.TextArea.TextView;
        if (view.Bounds.Width <= 0) return null;
        var position = Editor.TextArea.Caret.Position;
        var top = view.GetVisualPosition(position, VisualYPosition.LineTop) - view.ScrollOffset;
        var bottom = view.GetVisualPosition(position, VisualYPosition.LineBottom) - view.ScrollOffset;
        return view.TranslatePoint(top, this) is { } p ? new Rect(p.X, p.Y, 1, bottom.Y - top.Y) : null;
    }

    /// <summary>Il testo diventa <paramref name="text"/> (un passo solo di annulla) e il cursore va a <paramref name="caret"/>.</summary>
    public void ReplaceText(string text, int caret)
    {
        // Solo il tratto che cambia: riscrivere tutto rifarebbe ogni riga, e una pagina lunga salterebbe.
        var old = Editor.Document.Text;
        var shortest = Math.Min(old.Length, text.Length);
        var head = 0;
        while (head < shortest && old[head] == text[head]) head++;
        var tail = 0;
        while (tail < shortest - head && old[^(tail + 1)] == text[^(tail + 1)]) tail++;
        if (head + tail < Math.Max(old.Length, text.Length))
            Editor.Document.Replace(head, old.Length - head - tail, text[head..(text.Length - tail)]);
        CaretOffset = caret;
    }

    /// <summary>Un comando della barra (<see cref="MarkdownToolbarEditor"/>) sulla selezione, che resta sulle stesse parole.</summary>
    public void Apply(Func<string?, int, int, TextEditResult> command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (IsReadOnly) return;
        var result = command(Editor.Document.Text, Editor.SelectionStart, Editor.SelectionLength);
        ReplaceText(result.Text, result.SelectionStart);
        Editor.Select(result.SelectionStart, result.SelectionLength);
    }

    private int RawLine() => IsReadOnly || !Editor.TextArea.IsFocused ? -1 : _caretLine;

    private IBrush? Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;

    protected override Size MeasureOverride(Size availableSize)
    {
        _availableWidth = availableSize.Width;
        return base.MeasureOverride(availableSize);
    }

    private Control PhotoView(Guid id)
    {
        if (Photos is null || !Photos.TryGetValue(id, out var bytes)) return MissingPhoto(Strings.Diario_Editor_PhotoNotSaved);
        if (Decode(id, bytes) is not { } bitmap) return MissingPhoto(Strings.Diario_Photo_Missing);
        return new Image
        {
            Source = bitmap,
            // ponytail: margine fisso per Padding dell'editor (2 x 10) e barra di scorrimento.
            MaxWidth = Math.Max(1, _availableWidth - 40),
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
    }

    private Bitmap? Decode(Guid id, byte[]? bytes)
    {
        if (bytes is null) return null;
        if (_bitmaps.TryGetValue(id, out var cached))
        {
            if (ReferenceEquals(cached.Source, bytes)) return cached.Bitmap;
            cached.Bitmap?.Dispose();
        }
        Bitmap? bitmap;
        try { bitmap = new Bitmap(new MemoryStream(bytes)); }
        // Una miniatura che Skia non sa leggere si mostra come mancante: il testo resta modificabile.
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or NotSupportedException)
        { bitmap = null; }
        _bitmaps[id] = (bytes, bitmap);
        return bitmap;
    }

    // Le righe si ricostruiscono (Redraw) prima del prossimo disegno, quindi nessuna Image mostra una bitmap liberata.
    private void PruneBitmaps()
    {
        foreach (var id in _bitmaps.Keys.Where(id => Photos is null || !Photos.ContainsKey(id)).ToList())
        {
            _bitmaps[id].Bitmap?.Dispose();
            _bitmaps.Remove(id);
        }
    }

    private static TextBlock MissingPhoto(string text)
    {
        var block = new TextBlock { Text = text, FontStyle = FontStyle.Italic };
        block.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
        return block;
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (IsReadOnly) return;
        if (e.KeyModifiers == KeyModifiers.Control && e.Key is Key.B or Key.I)
        {
            Apply(e.Key == Key.B ? MarkdownToolbarEditor.ToggleBold : MarkdownToolbarEditor.ToggleItalic);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = ContinueList();
        }
    }

    /// <summary>Invio su una voce d'elenco: apre la voce successiva (numero +1); su una voce vuota svuota la riga e
    /// chiude l'elenco. Falso = non è un elenco, l'a capo lo fa l'editor.</summary>
    private bool ContinueList()
    {
        if (Editor.SelectionLength > 0) return false;
        var document = Editor.Document;
        var line = document.GetLineByOffset(Editor.CaretOffset);
        var text = document.GetText(line);
        var scan = DiaryLineScanner.Scan(text);
        if (scan.Block is not (DiaryBlock.Bullet or DiaryBlock.Numbered)) return false;
        if (Editor.CaretOffset - line.Offset < scan.MarkerLength) return false;

        if (string.IsNullOrWhiteSpace(text[scan.MarkerLength..]))
        {
            document.Replace(line.Offset, line.Length, string.Empty);
            return true;
        }

        var next = TextUtilities.GetNewLineFromDocument(document, line.LineNumber)
            + (scan.Block == DiaryBlock.Bullet ? text[..scan.MarkerLength] : $"{scan.Level + 1}. ");
        var at = Editor.CaretOffset;
        document.Insert(at, next);
        Editor.CaretOffset = at + next.Length;
        return true;
    }

    private void RedrawLine(int lineNumber)
    {
        var document = Editor.Document;
        if (lineNumber < 1 || lineNumber > document.LineCount) return;
        Editor.TextArea.TextView.Redraw(document.GetLineByNumber(lineNumber));
    }

    /// <summary>Svuota la cronologia di annulla. Lo chiama chi cambia la superficie (voce nuova ↔ voce in modifica): con
    /// testi uguali <see cref="PushToEditor"/> esce subito e Ctrl+Z porterebbe il testo di un'altra voce.</summary>
    public void ClearUndo() => Editor.Document.UndoStack.ClearAll();

    private void PushToEditor(string markdown)
    {
        if (Editor.Document.Text == markdown) return;
        _pushingText = true;
        try
        {
            Editor.Document.Text = markdown;
            // Un testo portato dal binding (voce da modificare, bozza, testo dopo Salva) non si annulla: Ctrl+Z
            // riporterebbe il testo di prima sotto un'altra voce. ReplaceText invece resta annullabile.
            Editor.Document.UndoStack.ClearAll();
        }
        finally { _pushingText = false; }
    }
}
