using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Recordum.UI.Diagnostics;

namespace Recordum.UI.Phone;

/// <summary>Il foglio "Nota veloce con le foto" (onda 5, Task 6; fogli.html schermo 7): sostituisce sul telefono
/// il composer della pagina per un diario col gesto Nota veloce. I suggerimenti <c>#tag</c> vivono dentro il foglio
/// (senza <c>Popup</c> verso il basso che finirebbe sotto la tastiera).</summary>
public sealed partial class PhoneQuickNoteSheet : UserControl, IPhoneRecordingSheet, IDisposable
{
    private readonly JournalQuickEntryViewModel? _vm;
    private CancellationTokenSource _sheetCts = new();
    private bool _applyingSuggestion;
    private bool _subscribed;
    private bool _disposed;

    public event EventHandler? Recorded;

    /// <summary>Solo per il designer e il caricatore XAML.</summary>
    public PhoneQuickNoteSheet() => InitializeComponent();

    public PhoneQuickNoteSheet(HabitScreenViewModel screen, JournalQuickEntryViewModel composer) : this()
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(composer);
        _vm = composer;
        composer.ErrorMessage = null;
        DataContext = composer;
        TitleText.Text = screen.Name;
        DayLine.DataContext = screen;

        if (!composer.CanCapturePhoto)
        {
            PhotoActionsGrid.ColumnDefinitions = new ColumnDefinitions("Auto,*");
            PhotoActionsGrid.ColumnSpacing = 0;
        }

        UpdateTagSuggestionsVisibility();
        UpdateActionButtons();
        DraftBox.PropertyChanged += OnDraftBoxPropertyChanged;
        TagSuggestions.AddHandler(Button.ClickEvent, OnTagSuggestionClick);
        TakePhotoButton.Click += OnTakePhotoClick;
        GalleryButton.Click += OnGalleryClick;
        SaveButton.Click += OnSaveClick;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!_disposed && _sheetCts.IsCancellationRequested)
        {
            _sheetCts.Dispose();
            _sheetCts = new CancellationTokenSource();
        }
        if (_vm is not null && !_subscribed)
        {
            _vm.PropertyChanged += OnComposerPropertyChanged;
            _subscribed = true;
            UpdateTagSuggestionsVisibility();
            UpdateActionButtons();
        }
        Dispatcher.UIThread.Post(() =>
        {
            if (TopLevel.GetTopLevel(DraftBox) is not null) DraftBox.Focus();
        }, DispatcherPriority.Loaded);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (!_disposed) _sheetCts.Cancel();
        if (_vm is not null && _subscribed)
        {
            _vm.PropertyChanged -= OnComposerPropertyChanged;
            _subscribed = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _sheetCts.Cancel();
        _sheetCts.Dispose();
    }

    private void OnComposerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(JournalQuickEntryViewModel.InlineSuggestions))
            UpdateTagSuggestionsVisibility();
        else if (e.PropertyName is nameof(JournalQuickEntryViewModel.IsSaving)
            or nameof(JournalQuickEntryViewModel.IsInserting))
            UpdateActionButtons();
    }

    private void UpdateActionButtons()
    {
        var enabled = _vm is { IsSaving: false, IsInserting: false };
        TakePhotoButton.IsEnabled = enabled;
        GalleryButton.IsEnabled = enabled;
        SaveButton.IsEnabled = enabled;
    }

    private void UpdateTagSuggestionsVisibility() =>
        TagSuggestions.IsVisible = _vm is { InlineSuggestions.Count: > 0 };

    private void OnDraftBoxPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_vm is null || _applyingSuggestion) return;
        if (e.Property == TextBox.TextProperty || e.Property == TextBox.CaretIndexProperty)
            _vm.UpdateInlineQuery(DraftBox.Text ?? string.Empty, DraftBox.CaretIndex);
    }

    private void OnTagSuggestionClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || e.Source is not Control { DataContext: string name }) return;
        var (text, caret) = _vm.AcceptInlineSuggestion(name);
        _applyingSuggestion = true;
        try
        {
            DraftBox.Text = text;
            DraftBox.CaretIndex = caret;
        }
        finally { _applyingSuggestion = false; }
        DraftBox.Focus();
    }

    private async void OnTakePhotoClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_vm is null || _disposed || _vm.IsSaving || _vm.IsInserting) return;
            await _vm.TakePhotoAsync(_sheetCts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) { }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneQuickNoteSheet.TakePhoto", ex);
        }
    }

    private async void OnGalleryClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_vm is null || _disposed || _vm.IsSaving || _vm.IsInserting) return;
            await _vm.AddPhotoAsync(_sheetCts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) { }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneQuickNoteSheet.Gallery", ex);
        }
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_vm is null || _vm.IsSaving || _vm.IsInserting) return;
            if (await _vm.TrySaveAsync(CancellationToken.None).ConfigureAwait(true))
                Recorded?.Invoke(this, EventArgs.Empty);
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneQuickNoteSheet.Save", ex);
        }
    }
}
