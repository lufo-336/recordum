using Avalonia.Controls;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Views.HabitScreen;

namespace Recordum.UI.Phone;

/// <summary>Pagina dell'abitudine spinta su Oggi: possiede lo scope DI della schermata
/// finché rimane nella pila di navigazione (al Task 7 diventa la pagina a sezioni).</summary>
public sealed class PhoneHabitPage : ContentPage, IDisposable
{
    private bool _disposed;

    public SubjectScreen Subject { get; }

    public Guid HabitNodeId { get; }

    public PhoneHabitPage(SubjectScreen subject, string title, Guid habitNodeId)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(title);
        Subject = subject;
        HabitNodeId = habitNodeId;
        Header = title;
        Content = new HabitScreenView { DataContext = subject.Screen };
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
        Subject.Scope.Dispose();
    }
}
