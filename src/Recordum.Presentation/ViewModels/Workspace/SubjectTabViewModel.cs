using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Presentation.ViewModels.HabitScreen;

namespace Recordum.Presentation.ViewModels.Workspace;

/// <summary>One open tab in the workspace shell. Wraps a per-tab <see cref="HabitScreenViewModel"/>
/// (its panes/content) and the tab's identity + preview state. A "preview" tab is the transient,
/// italic, single-click tab that the next single open replaces; pinning makes it persistent.</summary>
public sealed partial class SubjectTabViewModel : ObservableObject, IDisposable
{
    public Guid SubjectId { get; }
    public HabitScreenViewModel Screen { get; }

    /// <summary>Abitudine o gruppo: lo dice la schermata, appena ha caricato; prima, chi ha aperto la scheda.</summary>
    public WorkspaceTabKind Kind => !Screen.HasNode ? _openedAs : Screen.IsGroupNode ? WorkspaceTabKind.Group : WorkspaceTabKind.Habit;

    /// <summary>Il primo caricamento della schermata, avviato da <c>WorkspaceViewModel.OpenSubjectAsync</c>: chi riapre
    /// la scheda mentre carica lo aspetta.</summary>
    internal Task Loading { get; set; } = Task.CompletedTask;

    [ObservableProperty] private string _title;
    [ObservableProperty] private bool _isPreview;

    private readonly WorkspaceTabKind _openedAs;
    private readonly IDisposable _scope;
    private bool _disposed;

    /// <summary>Re-raised from <see cref="Screen"/>: the tab's last view column was closed (close this tab).</summary>
    public event EventHandler? AllColumnsClosed;
    /// <summary>Re-raised from <see cref="Screen"/>: the tab asks to export its subject.</summary>
    public event EventHandler? ExportRequested;
    /// <summary>Re-raised from the screen's Panoramica: a child row asks to open another subject.</summary>
    public event EventHandler<Guid>? ChildSelected;
    /// <summary>Re-raised from the screen's Panoramica: a new habit inside this group.</summary>
    public event EventHandler<Guid>? NewHabitRequested;
    /// <summary>L'abitudine (o il gruppo) è finita nel cestino: la scheda si chiude.</summary>
    public event EventHandler? SubjectGone;

    public SubjectTabViewModel(Guid subjectId, WorkspaceTabKind kind, string title,
        HabitScreenViewModel screen, IDisposable scope, bool isPreview)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(scope);
        SubjectId = subjectId;
        _openedAs = kind;
        Screen = screen;
        _scope = scope;
        _title = title;
        _isPreview = isPreview;

        Screen.AllColumnsClosed += OnScreenAllColumnsClosed;
        Screen.ExportRequested += OnScreenExportRequested;
        Screen.Panoramica.ChildSelected += OnScreenChildSelected;
        Screen.Panoramica.NewHabitRequested += OnScreenNewHabitRequested;
        Screen.SubjectGone += OnScreenSubjectGone;
        Screen.PropertyChanged += OnScreenPropertyChanged;
    }

    // Il nome lo dà l'abitudine: chi apre la scheda può non saperlo (al riavvio, una figlia di un gruppo chiuso), e una
    // rinomina in Configura si deve leggere anche qui.
    private void OnScreenPropertyChanged(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HabitScreenViewModel.Name) && Screen.HasNode) Title = Screen.Name;
    }

    private void OnScreenSubjectGone(object? s, EventArgs e) => SubjectGone?.Invoke(this, EventArgs.Empty);

    private void OnScreenAllColumnsClosed(object? s, EventArgs e) => AllColumnsClosed?.Invoke(this, EventArgs.Empty);
    private void OnScreenExportRequested(object? s, EventArgs e) => ExportRequested?.Invoke(this, EventArgs.Empty);
    private void OnScreenChildSelected(object? s, Guid id) => ChildSelected?.Invoke(this, id);
    private void OnScreenNewHabitRequested(object? s, Guid groupId) => NewHabitRequested?.Invoke(this, groupId);

    /// <summary>Promote a preview tab to a persistent one (no-op if already pinned).</summary>
    public void Pin() => IsPreview = false;

    /// <summary>Disposes the tab's DI scope, releasing its HabitScreenViewModel and scoped services. Idempotent.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Screen.AllColumnsClosed -= OnScreenAllColumnsClosed;
        Screen.ExportRequested -= OnScreenExportRequested;
        Screen.Panoramica.ChildSelected -= OnScreenChildSelected;
        Screen.Panoramica.NewHabitRequested -= OnScreenNewHabitRequested;
        Screen.SubjectGone -= OnScreenSubjectGone;
        Screen.PropertyChanged -= OnScreenPropertyChanged;
        _scope.Dispose();
    }
}
