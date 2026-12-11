using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Diagnostics;

namespace Recordum.UI.Phone;

/// <summary>Pagina del diario a tutto schermo sul telefono (onda 5, Task 7; cornice.html schermo 4):
/// <see cref="TextBox"/> in serif senza riscrittura riflessa verso la vista per preservare il compositore IME Android,
/// barra Markdown e suggerimenti <c>#tag</c> sopra la tastiera (via <c>NavigationHost.Margin</c> della cornice, senza
/// un secondo <see cref="KeyboardInsetTracker"/>).</summary>
public sealed partial class PhoneDiaryPage : ContentPage, IDisposable
{

    private readonly SubjectScreen? _subject;
    private readonly HabitScreenViewModel? _screen;
    private readonly bool _ownsScreen;
    private JournalQuickEntryViewModel? _composer;
    private JournalEntryRowViewModel? _editing;
    private CancellationTokenSource _pageCts = new();
    private Task? _insertingTask;
    private bool _syncingFromView;
    private bool _applyingToView;
    private bool _saving;
    private bool _closing;
    private bool _closed;
    private bool _disposed;

    /// <summary>Alzato quando l'utente chiede di chiudere la pagina (tocco su ✕ o salvataggio riuscito).</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Solo per il designer e il caricatore XAML.</summary>
    public PhoneDiaryPage() => InitializeComponent();

    public PhoneDiaryPage(SubjectScreen subject, bool ownsScreen) : this()
    {
        ArgumentNullException.ThrowIfNull(subject);
        _subject = subject;
        _screen = subject.Screen;
        _ownsScreen = ownsScreen;

        NavigationPage.SetHasNavigationBar(this, false);
        EditorBox.PlaceholderText = Strings.Phone_Diary_Placeholder;
        Avalonia.Automation.AutomationProperties.SetName(HeadingButton, Strings.Phone_Diary_Toolbar_Heading);
        Avalonia.Automation.AutomationProperties.SetName(BoldButton, Strings.Phone_Diary_Toolbar_Bold);
        Avalonia.Automation.AutomationProperties.SetName(ItalicButton, Strings.Phone_Diary_Toolbar_Italic);
        Avalonia.Automation.AutomationProperties.SetName(BulletButton, Strings.Phone_Diary_Toolbar_BulletList);
        Avalonia.Automation.AutomationProperties.SetName(HashButton, Strings.Phone_Diary_Toolbar_Tag);

        CloseButton.Click += OnCloseClick;
        SaveButton.Click += OnSaveClick;
        HeadingButton.Click += (_, _) => ApplyToolbarEdit(MarkdownToolbarEditor.ToggleHeading);
        BoldButton.Click += (_, _) => ApplyToolbarEdit(MarkdownToolbarEditor.ToggleBold);
        ItalicButton.Click += (_, _) => ApplyToolbarEdit(MarkdownToolbarEditor.ToggleItalic);
        BulletButton.Click += (_, _) => ApplyToolbarEdit(MarkdownToolbarEditor.ToggleBulletList);
        HashButton.Click += (_, _) => ApplyToolbarEdit(MarkdownToolbarEditor.InsertHash);
        TakePhotoButton.Click += OnTakePhotoClick;
        GalleryButton.Click += OnGalleryClick;
        TagSuggestions.AddHandler(Button.ClickEvent, OnTagSuggestionClick);
        EditorBox.PropertyChanged += OnEditorBoxPropertyChanged;

        _screen.PropertyChanged += OnScreenPropertyChanged;
        UpdateTitle();
        AttachComposer(_screen.JournalQuickEntry);
    }

    internal SubjectScreen? Subject => _subject;

    internal bool IsDisposed => _disposed;

    internal bool IsSaveInProgress => _saving || _composer is { IsSaving: true };

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!_disposed && _pageCts.IsCancellationRequested)
        {
            _pageCts.Dispose();
            _pageCts = new CancellationTokenSource();
        }
        Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed && _composer is not null && TopLevel.GetTopLevel(EditorBox) is not null)
                EditorBox.Focus();
        }, DispatcherPriority.Loaded);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (!_disposed) _pageCts.Cancel();
    }

    /// <summary>Percorso unico di chiusura (tocco su ✕ e Indietro dalla cornice): per una voce nuova attende
    /// <see cref="JournalQuickEntryViewModel.FlushDraftAsync"/> e chiude subito; per una voce in modifica con
    /// cambiamenti chiede conferma tramite <see cref="PhoneConfirmationDialog"/>. Se è in corso un salvataggio
    /// ignora la richiesta; se è in corso uno scatto o importazione annulla prima l'acquisizione e attende che
    /// finisca (inclusa la pulizia del file temporaneo) prima di chiudere la modifica e scrivere la bozza.</summary>
    public async Task<bool> RequestCloseAsync()
    {
        if (_disposed || _closing || _closed || IsSaveInProgress) return false;
        _closing = true;
        try
        {
            var composer = _composer;
            if (composer is not null)
            {
                if (composer.EditingEntry is { HasChanges: true } open)
                {
                    var dialog = new PhoneConfirmationDialog(() => this.FindAncestorOfType<PhoneShell>()?.Sheet);
#pragma warning disable CA1863 // conferma rara su chiusura modifica
                    var message = string.Format(CultureInfo.CurrentCulture, Strings.Diario_Editor_DiscardEdit_Message, open.TimeDisplay);
#pragma warning restore CA1863
                    var ok = await dialog.ConfirmAsync(
                        Strings.Diario_Editor_DiscardEdit_Title,
                        message,
                        Strings.Confirm_Discard).ConfigureAwait(true);
                    if (!ok || _disposed) return false;
                }
                if (composer.IsInserting || _insertingTask is { IsCompleted: false })
                    _pageCts.Cancel();
                if (_insertingTask is { } inserting)
                    await inserting.ConfigureAwait(true);
                if (_disposed) return false;
                if (composer.EditingEntry is not null)
                    composer.CancelEditCommand.Execute(null);
                await composer.FlushDraftAsync().ConfigureAwait(true);
            }
            if (_disposed) return false;
            _closed = true;
            return true;
        }
        finally
        {
            _closing = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _pageCts.Cancel();
        _pageCts.Dispose();
        if (_screen is not null) _screen.PropertyChanged -= OnScreenPropertyChanged;
        DetachComposer();
        if (_ownsScreen) _subject?.Scope.Dispose();
    }

    private void OnScreenPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_screen is null || _disposed) return;
        if (e.PropertyName is nameof(HabitScreenViewModel.Node) or nameof(HabitScreenViewModel.Name))
            UpdateTitle();
        else if (e.PropertyName == nameof(HabitScreenViewModel.JournalQuickEntry))
            AttachComposer(_screen.JournalQuickEntry);
    }

    private void AttachComposer(JournalQuickEntryViewModel? composer)
    {
        if (ReferenceEquals(_composer, composer)) return;
        DetachComposer();
        _composer = composer;
        DataContext = composer;
        if (_composer is not null)
        {
            _composer.ErrorMessage = null;
            _composer.PropertyChanged += OnComposerPropertyChanged;
            _editing = _composer.EditingEntry;
            SyncFromViewModel(resetCaret: true);
            if (TopLevel.GetTopLevel(EditorBox) is not null)
                Dispatcher.UIThread.Post(() => { if (!_disposed) EditorBox.Focus(); }, DispatcherPriority.Loaded);
        }
        else
        {
            _editing = null;
            ApplyTextAndCaret(string.Empty, 0, selectionLength: 0, updateComposer: false);
        }
        UpdateHeader();
        UpdateTagSuggestionsVisibility();
        UpdateControlsState();
    }

    private void DetachComposer()
    {
        if (_composer is null) return;
        _composer.PropertyChanged -= OnComposerPropertyChanged;
        _composer = null;
        _editing = null;
        DataContext = null;
    }

    private void OnComposerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_composer is null || _disposed) return;
        if (e.PropertyName == nameof(JournalQuickEntryViewModel.InlineSuggestions))
            UpdateTagSuggestionsVisibility();
        else if (e.PropertyName is nameof(JournalQuickEntryViewModel.IsSaving) or nameof(JournalQuickEntryViewModel.IsInserting))
            UpdateControlsState();
        else if (e.PropertyName is nameof(JournalQuickEntryViewModel.DraftStatus) or nameof(JournalQuickEntryViewModel.Day))
            UpdateHeader();
        else if (e.PropertyName == nameof(JournalQuickEntryViewModel.EditingEntry))
        {
            var now = _composer.EditingEntry;
            if (!ReferenceEquals(now, _editing))
            {
                _editing = now;
                SyncFromViewModel(resetCaret: true);
                UpdateHeader();
            }
        }
        else if (e.PropertyName == nameof(JournalQuickEntryViewModel.ActiveText))
        {
            // Mai riscrivere TextBox.Text mentre l'utente sta digitando (IME Android).
            if (_syncingFromView) return;
            var vmText = _composer.ActiveText;
            if (!string.Equals(EditorBox.Text ?? string.Empty, vmText, StringComparison.Ordinal))
                SyncFromViewModel(resetCaret: false);
        }
    }

    private void UpdateTitle()
    {
        TitleText.Text = _screen?.Name ?? string.Empty;
    }

    private void UpdateHeader()
    {
        if (_composer is null)
        {
            SubtitleText.Text = _screen?.SelectedDay.ToString("ddd d MMM", CultureInfo.CurrentCulture) ?? string.Empty;
            return;
        }
#pragma warning disable CA1863 // intestazione aggiornata solo su cambio giorno/bozza/modifica
        var baseText = _composer.EditingEntry is { } editing
            ? string.Format(CultureInfo.CurrentCulture, Strings.Diario_Editor_EditingBanner, editing.TimeDisplay)
            : _composer.Day.ToString("ddd d MMM", CultureInfo.CurrentCulture);
        SubtitleText.Text = _composer.DraftStatus switch
        {
            JournalDraftStatus.Saving => string.Format(CultureInfo.CurrentCulture, Strings.Phone_Diary_DraftSaving, baseText),
            JournalDraftStatus.Saved => string.Format(CultureInfo.CurrentCulture, Strings.Phone_Diary_DraftSaved, baseText),
            _ => baseText,
        };
#pragma warning restore CA1863
    }

    private void UpdateTagSuggestionsVisibility() =>
        TagSuggestions.IsVisible = _composer is { InlineSuggestions.Count: > 0 };

    private void UpdateControlsState()
    {
        var ready = _composer is not null;
        var notSaving = ready && !_saving && _composer is { IsSaving: false };
        var idle = notSaving && _composer is { IsInserting: false };
        EditorBox.IsReadOnly = !notSaving;
        CloseButton.IsEnabled = notSaving;
        SaveButton.IsEnabled = idle;
        TakePhotoButton.IsEnabled = idle;
        GalleryButton.IsEnabled = idle;
        HeadingButton.IsEnabled = notSaving;
        BoldButton.IsEnabled = notSaving;
        ItalicButton.IsEnabled = notSaving;
        BulletButton.IsEnabled = notSaving;
        HashButton.IsEnabled = notSaving;
    }

    private void SyncFromViewModel(bool resetCaret)
    {
        if (_composer is null) return;
        var text = _composer.ActiveText;
        var caret = resetCaret ? text.Length : Math.Clamp(EditorBox.CaretIndex, 0, text.Length);
        ApplyTextAndCaret(text, caret, selectionLength: 0, updateComposer: false);
    }

    private void OnEditorBoxPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_composer is null || _applyingToView) return;
        if (e.Property == TextBox.TextProperty)
        {
            var text = EditorBox.Text ?? string.Empty;
            _syncingFromView = true;
            try
            {
                if (!string.Equals(_composer.ActiveText, text, StringComparison.Ordinal))
                    _composer.ActiveText = text;
                _composer.UpdateInlineQuery(text, EditorBox.CaretIndex);
            }
            finally { _syncingFromView = false; }
        }
        else if (e.Property == TextBox.CaretIndexProperty)
        {
            _composer.UpdateInlineQuery(EditorBox.Text ?? string.Empty, EditorBox.CaretIndex);
        }
    }

    private void ApplyToolbarEdit(Func<string, int, int, TextEditResult> operation)
    {
        if (_composer is null || _composer.IsSaving) return;
        var text = EditorBox.Text ?? string.Empty;
        var a = Math.Clamp(EditorBox.SelectionStart, 0, text.Length);
        var b = Math.Clamp(EditorBox.SelectionEnd, 0, text.Length);
        var start = Math.Min(a, b);
        var length = Math.Abs(b - a);
        var result = operation(text, start, length);
        ApplyTextAndCaret(result.Text, result.SelectionStart, result.SelectionLength, updateComposer: true);
        EditorBox.Focus();
    }

    private void OnTagSuggestionClick(object? sender, RoutedEventArgs e)
    {
        if (_composer is null || e.Source is not Control { DataContext: string name }) return;
        var (text, caret) = _composer.AcceptInlineSuggestion(name);
        ApplyTextAndCaret(text, caret, selectionLength: 0, updateComposer: true);
        EditorBox.Focus();
    }

    private void ApplyTextAndCaret(string text, int selectionStart, int selectionLength, bool updateComposer)
    {
        _applyingToView = true;
        try
        {
            if (!string.Equals(EditorBox.Text, text, StringComparison.Ordinal))
                EditorBox.Text = text;
            var start = Math.Clamp(selectionStart, 0, text.Length);
            var end = Math.Clamp(start + Math.Max(0, selectionLength), 0, text.Length);
            // CaretIndex prima: in Avalonia impostarlo collassa la selezione, e la barra deve lasciarla com'è
            // (un secondo tocco su B/I toglie i marcatori dalla stessa parola).
            EditorBox.CaretIndex = end;
            EditorBox.SelectionStart = start;
            EditorBox.SelectionEnd = end;
        }
        finally { _applyingToView = false; }

        if (updateComposer && _composer is not null)
        {
            _syncingFromView = true;
            try
            {
                if (!string.Equals(_composer.ActiveText, text, StringComparison.Ordinal))
                    _composer.ActiveText = text;
                _composer.UpdateInlineQuery(text, EditorBox.CaretIndex);
            }
            finally { _syncingFromView = false; }
        }
    }

    private async void OnTakePhotoClick(object? sender, RoutedEventArgs e)
    {
        await RunInsertionAsync(
            static (c, text, caret, ct) => c.CapturePhotoAsync(text, caret, ct),
            "PhoneDiaryPage.TakePhoto",
            Strings.Diario_QuickEntry_Error_CameraFailed).ConfigureAwait(true);
    }

    private async void OnGalleryClick(object? sender, RoutedEventArgs e)
    {
        await RunInsertionAsync(
            static (c, text, caret, ct) => c.InsertPhotosAsync(text, caret, ct),
            "PhoneDiaryPage.Gallery",
            Strings.Diario_Editor_InsertImageFailed).ConfigureAwait(true);
    }

    private async Task RunInsertionAsync(
        Func<JournalQuickEntryViewModel, string, int, CancellationToken, Task<(string Text, int Caret)?>> run,
        string logTag,
        string errorMessage)
    {
        if (_composer is null || _disposed || _closing || _closed || _saving || _composer.IsSaving || _composer.IsInserting || _insertingTask is { IsCompleted: false })
            return;
        var composer = _composer;
        var textAtStart = EditorBox.Text ?? string.Empty;
        var caretAtStart = Math.Clamp(EditorBox.CaretIndex, 0, textAtStart.Length);
        var task = ExecuteInsertionAsync(composer, run, textAtStart, caretAtStart, logTag, errorMessage, _pageCts.Token);
        _insertingTask = task;
        try
        {
            await task.ConfigureAwait(true);
        }
        finally
        {
            if (ReferenceEquals(_insertingTask, task))
                _insertingTask = null;
        }
    }

    private async Task ExecuteInsertionAsync(
        JournalQuickEntryViewModel composer,
        Func<JournalQuickEntryViewModel, string, int, CancellationToken, Task<(string Text, int Caret)?>> run,
        string textAtStart,
        int caretAtStart,
        string logTag,
        string errorMessage,
        CancellationToken ct)
    {
        try
        {
            if (await run(composer, textAtStart, caretAtStart, ct).ConfigureAwait(true) is not { } r)
                return;
            if (!_disposed && !ct.IsCancellationRequested)
                InsertPhotoResult(r, caretAtStart);
        }
        catch (OperationCanceledException) { }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log(logTag, ex);
            if (!_disposed && ReferenceEquals(_composer, composer))
                composer.ErrorMessage = errorMessage;
        }
    }

    private void InsertPhotoResult((string Text, int Caret) result, int caretAtStart)
    {
        if (_disposed || _composer is null) return;
        var refs = result.Text[caretAtStart..result.Caret].TrimStart('\n');
        var (text, at) = JournalQuickEntryViewModel.InsertReferenceLines(EditorBox.Text ?? string.Empty, EditorBox.CaretIndex, refs);
        ApplyTextAndCaret(text, at, selectionLength: 0, updateComposer: true);
        EditorBox.Focus();
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        if (_disposed || _closing || _closed || IsSaveInProgress) return;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        if (_composer is null || _disposed || _closing || _closed || _saving || _composer.IsSaving || _composer.IsInserting) return;
        var saved = false;
        _saving = true;
        UpdateControlsState();
        try
        {
            if (await _composer.TrySaveAsync(CancellationToken.None).ConfigureAwait(true))
            {
                await _composer.FlushDraftAsync().ConfigureAwait(true);
                saved = true;
            }
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneDiaryPage.Save", ex);
        }
        finally
        {
            _saving = false;
            if (!_disposed) UpdateControlsState();
        }
        if (saved && !_disposed) CloseRequested?.Invoke(this, EventArgs.Empty);
    }
}
