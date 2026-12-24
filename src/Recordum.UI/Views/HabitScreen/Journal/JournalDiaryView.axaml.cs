using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Recordum.Presentation;

namespace Recordum.UI.Views.HabitScreen.Journal;

/// <summary>Il diario della sera (decisione 4): il <c>DiaryEditor</c> legato a <c>ActiveText</c>, con il menu <c>#</c> di
/// <see cref="TagMenuController"/>; "Inserisci immagine…" mette i riferimenti al cursore.
/// <para>È sempre la stessa view nelle tre misure (spec §7.5), così cambiandole il cursore, la selezione e l'annulla restano.
/// Quale misura lo dice la <see cref="HabitScreenViewModel"/> che la contiene; da sola è una colonna.</para></summary>
public partial class JournalDiaryView : UserControl, IWritingSurface
{
    // Quanto vicino al bordo dello schermo deve arrivare il mouse perché la barra torni, e quanto sotto per andarsene.
    private const double PeekAt = 6;
    private const double PeekUntil = 24;

    private readonly TagMenuController _tagMenu;
    private HabitScreenViewModel? _screen;
    private DiarySize _size;
    private bool _peeking;

    public JournalDiaryView()
    {
        InitializeComponent();
        _tagMenu = new TagMenuController(TagMenu, InlineList, Editor,
            () => Editor.Markdown,
            () => Editor.CaretOffset,
            Editor.ReplaceText,
            Editor.CaretBounds,
            Editor.TakeFocus);
        DataContextChanged += (_, _) =>
        {
            if (_watched is not null) _watched.PropertyChanged -= OnViewModelPropertyChanged;
            _watched = DataContext as JournalQuickEntryViewModel;
            if (_watched is not null) _watched.PropertyChanged += OnViewModelPropertyChanged;
            _editing = _watched?.EditingEntry;
            _tagMenu.ViewModel = _watched;
        };
        Editor.TextOrCaretChanged += (_, _) => _tagMenu.OnTextOrCaretChanged();

        Bar.Editor = Editor;
        Bar.ImageRequested += (_, _) => OnInsertImage(Bar, new RoutedEventArgs());
        // Un clic sul bianco intorno alla riga è un clic sul foglio.
        Sheet.PointerPressed += (_, e) =>
        {
            if (_size == DiarySize.Column || e.Handled) return;
            Editor.TakeFocus();
            e.Handled = true;
        };
        AddHandler(PointerMovedEvent, OnPointerMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        Editor.AddHandler(KeyDownEvent, (_, _) => Peek(false), RoutingStrategies.Tunnel, handledEventsToo: true);
        ApplySize();
    }

    // ---- Le tre misure ----

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Follow(this.FindAncestorOfType<HabitScreenView>()?.DataContext as HabitScreenViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Follow(null);
        base.OnDetachedFromVisualTree(e);
    }

    private void Follow(HabitScreenViewModel? screen)
    {
        if (_screen is not null) _screen.PropertyChanged -= OnScreenPropertyChanged;
        _screen = screen;
        if (_screen is not null) _screen.PropertyChanged += OnScreenPropertyChanged;
        Chrome.DataContext = _screen;
        _size = _screen?.DiarySize ?? DiarySize.Column;   // nasce già di questa misura: non è cresciuta
        ApplySize();
    }

    private void OnScreenPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(HabitScreenViewModel.DiarySize) or nameof(HabitScreenViewModel.IsDiaryBarShown)) ApplySize();
    }

    private void ApplySize()
    {
        var before = _size;
        _size = _screen?.DiarySize ?? DiarySize.Column;
        var page = _size != DiarySize.Column;
        var full = _size == DiarySize.FullScreen;
        var bar = _screen is { IsDiaryBarShown: true };
        if (!full || bar) _peeking = false;

        Classes.Set("page", page);
        ColumnActions.IsVisible = !page;
        Rest.IsVisible = !full;
        Foot.IsVisible = page;
        HintText.Text = full ? Strings.Diary_Hint_FullScreen : Strings.Diary_Hint_Window;
        Chrome.IsVisible = _size == DiarySize.Window || (full && (bar || _peeking));
        BarFrame.IsVisible = bar || _peeking;
        // Affacciata col mouse sta sopra il foglio, nella sua riga: il testo non si sposta sotto gli occhi.
        Grid.SetRow(Chrome, _peeking ? 1 : 0);

        if (_size == before) return;
        if (_size > before) Editor.TakeFocus();   // si allarga per scrivere
        Editor.BringCaretIntoView();
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_size != DiarySize.FullScreen || _screen is { IsDiaryBarShown: true }) return;
        var at = e.GetCurrentPoint(this);
        if (_peeking) Peek(at.Position.Y <= Chrome.Bounds.Height + PeekUntil);
        else if (at.Position.Y <= PeekAt && !at.Properties.IsLeftButtonPressed) Peek(true);   // non mentre si seleziona
    }

    private void Peek(bool peeking)
    {
        if (_peeking == peeking) return;
        _peeking = peeking;
        ApplySize();
    }

    public void TakeFocus()
    {
        Editor.TakeFocus();
        Editor.BringCaretIntoView();
    }

    // ---- La superficie: voce nuova o voce in modifica ----

    private JournalQuickEntryViewModel? _watched;
    private JournalEntryRowViewModel? _editing;

    // Cambia la superficie (voce nuova ↔ voce in modifica): l'annulla non deve portare il testo dell'una nell'altra (M3).
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(JournalQuickEntryViewModel.EditingEntry)) return;
        var now = _watched?.EditingEntry;
        if (ReferenceEquals(now, _editing)) return;
        _editing = now;
        Editor.ClearUndo();
    }

    // async void: e' un gestore di evento. InsertPhotosAsync riporta gli errori per file in ErrorMessage. Mentre l'import
    // gira (IsInserting) la superficie non cambia (Modifica, Annulla, giorno aspettano), ma il testo si'.
    private async void OnInsertImage(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not JournalQuickEntryViewModel { IsInserting: false } vm) return; // un inserimento alla volta
        var caret = Editor.CaretOffset;
        try
        {
            if (await vm.InsertPhotosAsync(Editor.Markdown, caret, CancellationToken.None).ConfigureAwait(true) is not { } r) return;
            // Il testo scritto durante l'import resta: dal risultato si prendono solo le righe di riferimento e si mettono
            // al cursore di adesso (un passo di annulla).
            var refs = r.Text[caret..r.Caret].TrimStart('\n');
            var (text, at) = JournalQuickEntryViewModel.InsertReferenceLines(Editor.Markdown, Editor.CaretOffset, refs);
            Editor.ReplaceText(text, at);
            Editor.TakeFocus();
        }
#pragma warning disable CA1031 // un'eccezione in un async void chiuderebbe l'app: si dice, il testo resta
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FailureLog.Write("JournalDiaryView insert image failed", ex);
            vm.ErrorMessage = Strings.Diario_Editor_InsertImageFailed;
        }
    }
}
