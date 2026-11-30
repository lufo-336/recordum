using Avalonia.Controls;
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
        Content = _view;
        subject.Screen.Panoramica.ChildSelected += OnChildSelected;
    }

    /// <summary>Un tocco su una figlia nella Panoramica di un gruppo: la cornice apre la figlia.</summary>
    public event EventHandler<Guid>? ChildSelected;

    private void OnChildSelected(object? sender, Guid id) => ChildSelected?.Invoke(this, id);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Subject.Screen.Panoramica.ChildSelected -= OnChildSelected;
        _view.Detach();
        Subject.Scope.Dispose();
    }
}
