using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitScreen.Notes;
using Recordum.UI.Diagnostics;

namespace Recordum.UI.Phone;

/// <summary>La nota a tutto schermo sul telefono (TEL5-16): il testo della nota con i suoi strumenti, aperta da
/// <c>PhoneShell.PushNoteAsync</c> sul <see cref="NotesViewModel"/> già caricato della pagina abitudine. Il testo passa
/// dal <c>TextBox</c> al ViewModel senza riscrittura riflessa (IME Android); la pagina non possiede il ViewModel.</summary>
public sealed partial class PhoneNotePage : ContentPage, IDisposable
{
    private NotesViewModel? _vm;
    private bool _syncingFromView;
    private bool _deleting;
    private bool _deleted;
    private bool _closed;
    private bool _disposed;

    /// <summary>Alzato quando l'utente chiede di tornare all'elenco (tocco su ← ) o dopo un'eliminazione.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Solo per il designer e il caricatore XAML.</summary>
    public PhoneNotePage() => InitializeComponent();

    public PhoneNotePage(NotesViewModel notes, string title) : this()
    {
        ArgumentNullException.ThrowIfNull(notes);
        _vm = notes;

        NavigationPage.SetHasNavigationBar(this, false);
        DataContext = notes;
        TitleText.Text = title;
        EditorBox.PlaceholderText = Strings.Phone_Note_Placeholder;
        SetEditorText(notes.EditorMarkdown, caretToEnd: true);
        UpdateSubtitle();

        BackButton.Click += (_, _) =>
        {
            if (!IsBusy && !_closed && !_disposed) CloseRequested?.Invoke(this, EventArgs.Empty);
        };
        ConfirmDeleteButton.Click += OnConfirmDeleteClick;
        EditorBox.PropertyChanged += OnEditorBoxPropertyChanged;
        notes.PropertyChanged += OnVmPropertyChanged;
    }

    internal bool IsBusy =>
        _deleting
        || _vm?.SaveCommand.IsRunning == true
        || _vm?.AddAttachmentCommand.IsRunning == true
        || _vm?.TakePhotoCommand.IsRunning == true;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // Solo una nota nuova (vuota) apre la tastiera; una nota esistente si legge finché non si tocca il testo.
        Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed && !_closed && _vm?.SelectedNote is { } row && string.IsNullOrEmpty(row.Note.BodyMd)
                && TopLevel.GetTopLevel(EditorBox) is not null)
                EditorBox.Focus();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Indietro interno: chiude per primo il visore, poi le versioni, poi la conferma di eliminazione.
    /// Ritorna false se non c'era nulla da chiudere (allora la cornice chiude la pagina).</summary>
    public bool HandleBack()
    {
        if (_vm is null || _disposed) return false;
        if (_vm.IsLightboxOpen)
        {
            _vm.CloseLightboxCommand.Execute(null);
            return true;
        }
        if (_vm.IsShowingHistory)
        {
            _vm.HideHistoryCommand.Execute(null);
            return true;
        }
        if (_vm.IsConfirmingDelete)
        {
            _vm.CancelDeleteCommand.Execute(null);
            return true;
        }
        return false;
    }

    /// <summary>Percorso unico di chiusura, chiamato dalla cornice prima del Pop: attende il salvataggio (o lo scarto
    /// della nota vuota lasciata) e chiude visore, versioni e conferma se aperti. Idempotente.</summary>
    public async Task PrepareCloseAsync()
    {
        if (_closed || _vm is null || _disposed) return;
        _closed = true;
        var vm = _vm;
        if (!_deleted && !_deleting) await vm.SavePendingAsync().ConfigureAwait(true);
        if (_disposed) return;
        if (vm.IsLightboxOpen) vm.CloseLightboxCommand.Execute(null);
        if (vm.IsShowingHistory) vm.HideHistoryCommand.Execute(null);
        if (vm.IsConfirmingDelete) vm.CancelDeleteCommand.Execute(null);
    }

    /// <summary>Versione sincrona per i rilasci della cornice. Idempotente.</summary>
    public void PrepareClose() => _ = PrepareCloseSafeAsync();

    private async Task PrepareCloseSafeAsync()
    {
        try
        {
            await PrepareCloseAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // rilascio sincrono della cornice: l'errore si registra, non deve sfuggire
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneNotePage.PrepareClose", ex);
        }
    }

    /// <summary>Salva eventuali modifiche non ancora salvate senza chiudere né scartare (pausa dell'app).</summary>
    public Task FlushAsync() =>
        _closed || _disposed || _deleting || _deleted || _vm is null
            ? Task.CompletedTask
            : _vm.FlushAsync();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_vm is not null) _vm.PropertyChanged -= OnVmPropertyChanged;
        EditorBox.PropertyChanged -= OnEditorBoxPropertyChanged;
        _vm = null;
        DataContext = null;
    }

    private async void OnConfirmDeleteClick(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || _disposed || _deleting) return;
        _deleting = true;
        var deleted = false;
        try
        {
            await _vm.ConfirmDeleteCommand.ExecuteAsync(null).ConfigureAwait(true);
            _deleted = true;
            deleted = true;
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneNotePage.Delete", ex);
        }
        finally
        {
            _deleting = false;
        }
        if (deleted && !_disposed) CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    // Vista → ViewModel: il testo digitato va al VM senza che il VM lo riscriva nella vista.
    private void OnEditorBoxPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_vm is null || _disposed || e.Property != TextBox.TextProperty) return;
        var text = EditorBox.Text ?? string.Empty;
        _syncingFromView = true;
        try
        {
            if (!string.Equals(_vm.EditorMarkdown, text, StringComparison.Ordinal))
                _vm.EditorMarkdown = text;
        }
        finally { _syncingFromView = false; }
    }

    // ViewModel → vista: solo quando il cambio non viene dalla vista (ripristino di una versione, altra nota).
    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is null || _deleting || _deleted || _closed || _disposed) return;
        if (e.PropertyName == nameof(NotesViewModel.SelectedNote))
        {
            if (_vm.SelectedNote is null)
            {
                CloseRequested?.Invoke(this, EventArgs.Empty);
                return;
            }
            UpdateSubtitle();
            SyncFromViewModel();
        }
        else if (e.PropertyName == nameof(NotesViewModel.EditorMarkdown))
        {
            SyncFromViewModel();
        }
        else if (e.PropertyName == nameof(NotesViewModel.IsShowingHistory) && _vm.IsShowingHistory
                 || e.PropertyName == nameof(NotesViewModel.IsLightboxOpen) && _vm.IsLightboxOpen)
        {
            // Chiude la tastiera così non copre Ripristina né le foto del visore.
            // Avalonia 12 non ha ClearFocus: il fuoco passa alla pagina stessa (focusabile solo per questo).
            Focusable = true;
            Focus();
        }
    }

    private void SyncFromViewModel()
    {
        if (_syncingFromView || _vm is null) return;
        if (!string.Equals(EditorBox.Text ?? string.Empty, _vm.EditorMarkdown, StringComparison.Ordinal))
            SetEditorText(_vm.EditorMarkdown, caretToEnd: true);
    }

    private void SetEditorText(string text, bool caretToEnd)
    {
        if (!string.Equals(EditorBox.Text ?? string.Empty, text, StringComparison.Ordinal))
            EditorBox.Text = text;
        if (caretToEnd) EditorBox.CaretIndex = text.Length;
    }

    private void UpdateSubtitle()
    {
        SubtitleText.Text = _vm?.SelectedNote is { } row
            ? $"{row.AnchorDateDisplay} · {row.CreatedAtTimeDisplay}"
            : string.Empty;
    }
}
