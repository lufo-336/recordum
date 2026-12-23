using Avalonia.Controls;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Recordum.Presentation.ViewModels.Workspace;

namespace Recordum.UI.Phone;

/// <summary>Pagina dell'abitudine spinta su Oggi: possiede lo scope DI della schermata
/// finché rimane nella pila di navigazione.</summary>
public sealed class PhoneHabitPage : ContentPage, IDisposable
{
    private readonly PhoneHabitView _view;
    private bool _disposed;

    internal bool IsDisposed => _disposed;

    public SubjectScreen Subject { get; }

    public Guid HabitNodeId { get; }

    public PhoneHabitPage(SubjectScreen subject, string title, Guid habitNodeId)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(title);
        Subject = subject;
        HabitNodeId = habitNodeId;
        // Il nome sta già nella testa della pagina (colore dell'abitudine): la barra in alto mostra solo ←.
        _ = title;
        _view = new PhoneHabitView { DataContext = subject.Screen };
        _view.DiaryRequested += OnDiaryRequested;
        _view.NoteRequested += OnNoteRequested;
        Content = _view;
        subject.Screen.Panoramica.ChildSelected += OnChildSelected;
        subject.Screen.Panoramica.NewHabitRequested += OnNewHabitRequested;
    }

    /// <summary>Un tocco su una figlia nella Panoramica di un gruppo: la cornice apre la figlia.</summary>
    public event EventHandler<Guid>? ChildSelected;

    /// <summary>La pagina di un gruppo vuoto chiede un'abitudine dentro di sé.</summary>
    public event EventHandler<Guid>? NewHabitRequested;

    /// <summary>Richiesta di apertura del diario a tutto schermo (nuova voce se null, modifica se valorizzata).</summary>
    public event EventHandler<JournalEntryRowViewModel?>? DiaryRequested;

    private void OnChildSelected(object? sender, Guid id) => ChildSelected?.Invoke(this, id);

    private void OnNewHabitRequested(object? sender, Guid groupId) => NewHabitRequested?.Invoke(this, groupId);

    /// <summary>Richiesta di apertura della nota a tutto schermo (sezione Note sul telefono).</summary>
    public event EventHandler? NoteRequested;

    private void OnDiaryRequested(object? sender, JournalEntryRowViewModel? entry) =>
        DiaryRequested?.Invoke(this, entry);

    private void OnNoteRequested(object? sender, EventArgs e) =>
        NoteRequested?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Subject.Screen.Panoramica.ChildSelected -= OnChildSelected;
        Subject.Screen.Panoramica.NewHabitRequested -= OnNewHabitRequested;
        _view.DiaryRequested -= OnDiaryRequested;
        _view.NoteRequested -= OnNoteRequested;
        _view.Detach();
        Subject.Scope.Dispose();
    }
}
