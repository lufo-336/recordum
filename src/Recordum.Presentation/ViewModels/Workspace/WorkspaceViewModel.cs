using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions.Services;
using Recordum.Presentation.ViewModels.HabitScreen;

namespace Recordum.Presentation.ViewModels.Workspace;

/// <summary>Owns the tabbed workspace shell: the open subject tabs, the always-present Panoramica
/// (active when no subject tab is), the preview/pin lifecycle, and light session persistence.
/// Ships no XAML; Plans 2–3 render it.</summary>
public sealed partial class WorkspaceViewModel : ObservableObject, IDisposable
{
    // 340 dalla direzione visiva (§5, spec 2026-10-28): la Home con l'intestazione dei giorni e gli strumenti non sta in 280.
    internal const double DefaultSidebarWidth = 340d;
    internal const double MaxSidebarWidth = 460d;   // matches the drag clamp in MainWindow.OnSidebarSplitterDragCompleted
    internal const string StateSettingKey = "ui.workspace";

    private readonly ISubjectScreenFactory _screenFactory;
    private readonly IAppSettingService _appSettings;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private SubjectTabViewModel? _previewTab;
    private bool _restoring;
    private bool _disposed;

    public ObservableCollection<SubjectTabViewModel> Tabs { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPanoramicaActive))]
    [NotifyPropertyChangedFor(nameof(IsFocusZen))]
    [NotifyPropertyChangedFor(nameof(IsDiaryPageShown))]
    [NotifyPropertyChangedFor(nameof(IsFullScreen))]
    private SubjectTabViewModel? _activeSubjectTab;

    [ObservableProperty] private bool _sidebarCollapsed;
    [ObservableProperty] private double _sidebarWidth = DefaultSidebarWidth;

    public bool IsPanoramicaActive => ActiveSubjectTab is null;

    /// <summary>True when the active tab's screen has a column focused. The shell hides the sidebar +
    /// tab strip so the focused panel fills the window — a workspace-level "zen" focus (spec §3.6,
    /// escalated from per-column focus to the whole shell). Session-only; only the *active* tab drives it.</summary>
    public bool IsFocusZen => ActiveSubjectTab?.Screen.IsFocusActive == true;

    /// <summary>La scheda attiva è un diario a tutta finestra o a schermo intero.</summary>
    public bool IsDiaryPageShown => ActiveSubjectTab?.Screen.DiarySize is DiarySize.Window or DiarySize.FullScreen;

    /// <summary>La scheda attiva è un diario a schermo intero: la finestra toglie tutto il resto.</summary>
    public bool IsFullScreen => ActiveSubjectTab?.Screen.IsFullScreen == true;

    // Lo schermo intero vale finché si guarda quella scheda: lasciandola finisce, e tornandoci la pagina è a tutta finestra.
    partial void OnActiveSubjectTabChanging(SubjectTabViewModel? oldValue, SubjectTabViewModel? newValue)
        => oldValue?.Screen.LeaveFullScreen();

    // Keep IsFocusZen in sync with the active screen's focus toggle: follow only the active tab's
    // screen, re-pointing the subscription whenever the active tab changes.
    partial void OnActiveSubjectTabChanged(SubjectTabViewModel? oldValue, SubjectTabViewModel? newValue)
    {
        if (oldValue is not null) oldValue.Screen.PropertyChanged -= OnActiveScreenPropertyChanged;
        if (newValue is not null) newValue.Screen.PropertyChanged += OnActiveScreenPropertyChanged;
    }

    private void OnActiveScreenPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HabitScreenViewModel.IsFocusActive))
            OnPropertyChanged(nameof(IsFocusZen));
        else if (e.PropertyName == nameof(HabitScreenViewModel.DiarySize))
            OnPropertyChanged(nameof(IsDiaryPageShown));
        else if (e.PropertyName == nameof(HabitScreenViewModel.IsFullScreen))
            OnPropertyChanged(nameof(IsFullScreen));
    }

    /// <summary>Raised when a tab asks to export its subject (bubbled from the tab's screen).</summary>
    public event EventHandler<SubjectTabViewModel>? ExportRequested;

    /// <summary>La pagina di un gruppo vuoto chiede un'abitudine dentro di sé.</summary>
    public event EventHandler<Guid>? NewHabitRequested;
    public WorkspaceViewModel(ISubjectScreenFactory screenFactory, IAppSettingService appSettings)
    {
        ArgumentNullException.ThrowIfNull(screenFactory);
        ArgumentNullException.ThrowIfNull(appSettings);
        _screenFactory = screenFactory;
        _appSettings = appSettings;
    }

    /// <summary>Make the Panoramica the active view (no subject tab selected).</summary>
    public void ActivatePanoramica() => ActiveSubjectTab = null;

    /// <summary>Collapse/expand the tree sidebar. Bound to the title-bar ☰ and the ⌂ ribbon button
    /// (the latter via <c>MainWindowViewModel.ShowHome</c>), so it is public, not just a command.</summary>
    [RelayCommand]
    public void ToggleSidebar() => SidebarCollapsed = !SidebarCollapsed;

    /// <summary>Parameterized wrapper so the tab strip's ✕ button can bind with a CommandParameter.</summary>
    [RelayCommand]
    private void CloseTabCmd(SubjectTabViewModel? tab)
    {
        if (tab is not null) CloseTab(tab);
    }

    /// <summary>Ctrl+W: close the active tab (no-op on Panoramica).</summary>
    [RelayCommand]
    private void CloseActiveTab()
    {
        if (ActiveSubjectTab is { } t) CloseTab(t);
    }

    /// <summary>Tab pin-icon click: a preview tab gets pinned; a pinned tab is demoted back to the
    /// single preview slot (promoting any other current preview first, to keep one preview at most).</summary>
    [RelayCommand]
    private void TogglePin(SubjectTabViewModel? tab)
    {
        if (tab is null) return;
        if (tab.IsPreview)
        {
            tab.Pin();
            if (_previewTab == tab) _previewTab = null;
        }
        else
        {
            if (_previewTab is not null && _previewTab != tab) _previewTab.Pin();
            tab.IsPreview = true;
            _previewTab = tab;
        }
    }

    /// <summary>Open a subject as a tab. Single open = a transient preview tab that the next single
    /// open replaces; <paramref name="pin"/> = a persistent tab. Re-opening an already-open subject
    /// just activates it (spec §3.3).</summary>
    public async Task OpenSubjectAsync(Guid subjectId, WorkspaceTabKind kind, string title,
        bool pin = false, CancellationToken ct = default)
    {
        var existing = Tabs.FirstOrDefault(t => t.SubjectId == subjectId);
        if (existing is not null)
        {
            if (pin) existing.Pin();
            if (!existing.IsPreview) _previewTab = _previewTab == existing ? null : _previewTab;
            ActiveSubjectTab = existing;
            // Chi apre e poi agisce sulla schermata (la Home le dà il giorno scelto) non la trova a metà caricamento.
            await existing.Loading.ConfigureAwait(true);
            return;
        }

        var created = _screenFactory.Create();
        var tab = new SubjectTabViewModel(subjectId, kind, title, created.Screen, created.Scope, isPreview: !pin);
        tab.AllColumnsClosed += (_, _) => CloseTab(tab);
        tab.ExportRequested += (_, _) => ExportRequested?.Invoke(this, tab);
        tab.ChildSelected += (_, id) => _ = OpenChildAsync(tab, id);
        tab.NewHabitRequested += (_, groupId) => NewHabitRequested?.Invoke(this, groupId);
        tab.SubjectGone += (_, _) => CloseTab(tab);

        // Valori digitati e non ancora registrati (le serie di una sessione): l'anteprima diventa una scheda sua, invece di
        // sparire con quello che c'è dentro. Un testo a metà si salva da solo.
        if (!pin && _previewTab is { Screen.HasUnrecordedValues: true } typing) { typing.Pin(); _previewTab = null; }

        var previewIdx = !pin && _previewTab is not null ? Tabs.IndexOf(_previewTab) : -1;
        if (previewIdx >= 0)
        {
            var replaced = Tabs[previewIdx];
            Tabs[previewIdx] = tab;       // replace the existing preview tab in place (no accumulation)
            replaced.Dispose();           // release the discarded preview tab's scope
        }
        else
        {
            Tabs.Add(tab);
        }
        _previewTab = pin ? null : tab;
        ActiveSubjectTab = tab;

        tab.Loading = created.Screen.LoadAsync(subjectId, ct);
        await tab.Loading.ConfigureAwait(true);
    }

    /// <summary>Una riga della Panoramica apre la sua scheda. Nome e tipo li sa il gruppo che la mostra: l'elenco della Home
    /// può non averla (gruppo chiuso, filtro, «nascondi completate»).</summary>
    private async Task OpenChildAsync(SubjectTabViewModel group, Guid id)
    {
        try
        {
            if (group.Screen.Panoramica.Children.FirstOrDefault(c => c.HabitNodeId == id) is not { } child) return;
            await OpenSubjectAsync(id, child.IsGroup ? WorkspaceTabKind.Group : WorkspaceTabKind.Habit, child.Name).ConfigureAwait(true);
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"OpenChildAsync failed: {ex}"); }
    }

    public void PinActiveTab()
    {
        if (ActiveSubjectTab is { } t)
        {
            t.Pin();
            if (_previewTab == t) _previewTab = null;
        }
    }

    public void ActivateTab(SubjectTabViewModel tab) => ActiveSubjectTab = tab;

    public void CloseTab(SubjectTabViewModel tab)
    {
        var idx = Tabs.IndexOf(tab);
        if (idx < 0) return;
        if (_previewTab == tab) _previewTab = null;
        // Si guarda prima di toglierla: la striscia, legata nei due versi, azzera la scheda davanti appena la sua sparisce.
        var inFront = ActiveSubjectTab == tab;
        Tabs.RemoveAt(idx);
        if (inFront) ActiveSubjectTab = Tabs.Count == 0 ? null : Tabs[Math.Min(idx, Tabs.Count - 1)];
        tab.Dispose();
    }

    public void MoveTab(SubjectTabViewModel tab, int newIndex)
    {
        var old = Tabs.IndexOf(tab);
        if (old < 0) return;
        newIndex = Math.Clamp(newIndex, 0, Tabs.Count - 1);
        if (old != newIndex) Tabs.Move(old, newIndex);
    }

    /// <summary>Called when the user mutates a subject (saved a diary entry, recorded a completion,
    /// edited config). Promotes that subject's preview tab to a persistent one (spec §3.3). Plan 3
    /// wires the per-tab save paths to call this; in Plan 1 it is unit-tested directly.</summary>
    public void NotifySubjectEdited(Guid subjectId)
    {
        var tab = Tabs.FirstOrDefault(t => t.SubjectId == subjectId && t.IsPreview);
        if (tab is null) return;
        tab.Pin();
        if (_previewTab == tab) _previewTab = null;
    }

    /// <summary>Persist the light session state (pinned tabs + active + sidebar) to <c>ui.workspace</c>.
    /// Suppressed while <see cref="RestoreStateAsync"/> is replaying (the restored state == the persisted
    /// state, and the replay mutates many properties — saving each would be a write storm). Serialized via
    /// a gate so two near-simultaneous changes can't both INSERT a not-yet-existing key (UNIQUE violation).</summary>
    public async Task SaveStateAsync(CancellationToken ct = default)
    {
        // Suppressed during restore (replay == persisted state) and after Dispose: shutdown clears Tabs,
        // firing the host's CollectionChanged → here, but the DI scope/DbContext is already disposed.
        if (_restoring || _disposed) return;
        var state = new WorkspaceState
        {
            SidebarCollapsed = SidebarCollapsed,
            SidebarWidth = SidebarWidth,
            ActiveTabId = ActiveSubjectTab?.SubjectId.ToString() ?? WorkspaceState.PanoramicaId,
            Tabs = Tabs.Where(t => !t.IsPreview)
                       .Select(t => new WorkspaceTabState(t.SubjectId, t.Kind))
                       .ToList(),
        };
        var json = state.ToJson();
        await _saveGate.WaitAsync(ct).ConfigureAwait(true);
        try
        {
            await _appSettings.SetAsync(StateSettingKey, json, ct).ConfigureAwait(true);
        }
        finally
        {
            _saveGate.Release();
        }
    }

    /// <summary>Reopen pinned tabs + active tab + sidebar from <c>ui.workspace</c>. <paramref name="titleResolver"/>
    /// supplies a fresh title for each persisted subject (the workspace doesn't depend on the node service).
    /// A stale legacy <c>ui.open_columns</c> value is never parsed.</summary>
    public async Task RestoreStateAsync(Func<Guid, WorkspaceTabKind, string> titleResolver, CancellationToken ct = default)
    {
        var state = WorkspaceState.FromJson(await _appSettings.GetAsync(StateSettingKey, ct).ConfigureAwait(true));
        if (state is null) return;

        _restoring = true;
        try
        {
            SidebarCollapsed = state.SidebarCollapsed;
            // Clamp a previously-persisted width to the drag max: an older session could have stored a
            // huge value that would make the tree sidebar swallow the window (the "black space" report).
            if (state.SidebarWidth > 0) SidebarWidth = Math.Min(state.SidebarWidth, MaxSidebarWidth);

            foreach (var t in state.Tabs)
            {
                await OpenSubjectAsync(t.SubjectId, t.Kind, titleResolver(t.SubjectId, t.Kind), pin: true, ct).ConfigureAwait(true);
                // Sparita mentre l'app era chiusa («Unisci», un backup ripristinato): una scheda vuota non serve a nessuno.
                if (Tabs.FirstOrDefault(x => x.SubjectId == t.SubjectId) is { Screen.HasNode: false } empty) CloseTab(empty);
            }

            if (state.ActiveTabId == WorkspaceState.PanoramicaId || !Guid.TryParse(state.ActiveTabId, out var activeId))
                ActivatePanoramica();
            else
                ActiveSubjectTab = Tabs.FirstOrDefault(t => t.SubjectId == activeId);
        }
        finally
        {
            _restoring = false;
        }
    }

    /// <summary>Dispose every open tab's DI scope (app shutdown). Plan 1 deferred this here.</summary>
    public void Dispose()
    {
        _disposed = true;   // set before clearing Tabs: the CollectionChanged → SaveStateAsync must no-op
        if (ActiveSubjectTab is not null) ActiveSubjectTab.Screen.PropertyChanged -= OnActiveScreenPropertyChanged;
        foreach (var tab in Tabs) tab.Dispose();
        Tabs.Clear();
        _saveGate.Dispose();
    }
}
