using Avalonia.Controls;
using Avalonia.Interactivity;
using Recordum.Presentation.ViewModels.HabitScreen.Notes;
using Recordum.UI.Diagnostics;

namespace Recordum.UI.Phone;

/// <summary>Sezione Note in <see cref="PhoneHabitView"/> sul telefono (TEL5-16): solo l'elenco delle note. Un tocco su
/// una riga la seleziona e alza <see cref="NoteRequested"/>; «Nuova nota» crea una bozza e, se è riuscita, alza lo stesso
/// evento. È la cornice (<c>PhoneShell</c>) ad aprire la <c>PhoneNotePage</c> a tutto schermo.</summary>
public partial class PhoneNotesSectionView : UserControl
{
    private bool _creating;

    /// <summary>Alzato quando l'utente tocca una nota o crea una nota nuova: la pagina della nota va aperta.</summary>
    public event EventHandler? NoteRequested;

    public PhoneNotesSectionView()
    {
        InitializeComponent();
        NewNoteButton.Click += OnNewNoteClick;
        NotesList.AddHandler(Button.ClickEvent, OnNoteRowClick);
    }

    private async void OnNewNoteClick(object? sender, RoutedEventArgs e)
    {
        if (_creating || DataContext is not NotesViewModel vm || vm.IsReadOnlyLegacy || vm.NewCommand.IsRunning) return;
        _creating = true;
        try
        {
            await vm.NewCommand.ExecuteAsync(null).ConfigureAwait(true);
            if (vm.SelectedNote is not null) NoteRequested?.Invoke(this, EventArgs.Empty);
        }
#pragma warning disable CA1031 // gestore async void: un guasto non deve uscire sul dispatcher
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("PhoneNotesSection.New", ex);
        }
        finally
        {
            _creating = false;
        }
    }

    private void OnNoteRowClick(object? sender, RoutedEventArgs e)
    {
        if (_creating || DataContext is not NotesViewModel vm) return;
        if (e.Source is not Control { DataContext: NoteRowViewModel row }) return;
        vm.SelectedNote = row;
        NoteRequested?.Invoke(this, EventArgs.Empty);
    }
}
