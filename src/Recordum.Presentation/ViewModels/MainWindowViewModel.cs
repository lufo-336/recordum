using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.Presentation.ViewModels.Export;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;

namespace Recordum.Presentation.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly IAppSettingService _appSettings;
    private readonly IExportDialogLauncher _exportLauncher;
    private readonly IBackupDialogLauncher _backupLauncher;
    private readonly ISettingsWindowLauncher _settingsLauncher;
    private readonly IApplicationLifetime _lifetime;

    public HomeViewModel Home { get; }

    public WorkspaceViewModel Workspace { get; }
    public TimerStatusBarViewModel TimerStatusBar { get; }
    public Charts.ChartsWorkspaceViewModel Charts { get; }

    /// <summary>«Diario» nella barra a sinistra.</summary>
    public DiaryEntranceViewModel Diary { get; }
    public BackupHistoryViewModel BackupHistory { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHomeWorkspace))]
    [NotifyPropertyChangedFor(nameof(IsChartsWorkspace))]
    [NotifyPropertyChangedFor(nameof(IsBackupHistoryWorkspace))]
    [NotifyPropertyChangedFor(nameof(IsTodayShown))]
    [NotifyPropertyChangedFor(nameof(IsDiaryShown))]
    [NotifyPropertyChangedFor(nameof(IsFullScreen))]
    private AppWorkspace _currentWorkspace = AppWorkspace.Home;

    public bool IsHomeWorkspace => CurrentWorkspace == AppWorkspace.Home;
    public bool IsChartsWorkspace => CurrentWorkspace == AppWorkspace.Charts;
    public bool IsBackupHistoryWorkspace => CurrentWorkspace == AppWorkspace.BackupHistory;

    /// <summary>Quale voce della barra è accesa: «Diario» mentre si guarda la sua pagina, altrimenti «Oggi».</summary>
    public bool IsDiaryShown => IsHomeWorkspace && Workspace.IsDiaryPageShown;
    public bool IsTodayShown => IsHomeWorkspace && !Workspace.IsDiaryPageShown;

    /// <summary>Un diario a schermo intero: la finestra è solo la sua pagina.</summary>
    public bool IsFullScreen => IsHomeWorkspace && Workspace.IsFullScreen;

    /// <summary>Hides the left icon ribbon (the 44px Home/Charts/Backup strip). Toggled by the
    /// title-bar ☰. Independent of the Home-tree sidebar collapse (<see cref="WorkspaceViewModel.SidebarCollapsed"/>),
    /// which the ⌂ ribbon icon still drives.</summary>
    [ObservableProperty] private bool _ribbonCollapsed;

    public MainWindowViewModel(
        HomeViewModel home,
        IAppSettingService appSettings,
        TimerStatusBarViewModel timerStatusBar,
        WorkspaceViewModel workspace,
        Charts.ChartsWorkspaceViewModel charts,
        DiaryEntranceViewModel diary,
        IExportDialogLauncher exportLauncher,
        IBackupDialogLauncher backupLauncher,
        BackupHistoryViewModel backupHistory,
        ISettingsWindowLauncher settingsLauncher,
        IApplicationLifetime lifetime)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(appSettings);
        ArgumentNullException.ThrowIfNull(timerStatusBar);
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(charts);
        ArgumentNullException.ThrowIfNull(diary);
        ArgumentNullException.ThrowIfNull(exportLauncher);
        ArgumentNullException.ThrowIfNull(backupLauncher);
        ArgumentNullException.ThrowIfNull(backupHistory);
        ArgumentNullException.ThrowIfNull(settingsLauncher);
        ArgumentNullException.ThrowIfNull(lifetime);
        Home = home;
        _appSettings = appSettings;
        TimerStatusBar = timerStatusBar;
        Workspace = workspace;
        Charts = charts;
        Diary = diary;
        Diary.DiaryChosen += OnDiaryChosen;
        Diary.DiaryCreated += OnDiaryCreated;
        _exportLauncher = exportLauncher;
        _backupLauncher = backupLauncher;
        BackupHistory = backupHistory;
        _settingsLauncher = settingsLauncher;
        _lifetime = lifetime;
        Home.PropertyChanged += OnHomePropertyChanged;
        Home.HabitActivationRequested += OnHabitActivationRequested;
        Home.SelectedRowClicked += OnSelectedRowClicked;
        Home.GroupCreated += OnHomeGroupCreated;
        // Empty-click in the tree → full-width Home, even when SelectedRow is already null (the row of the active tab can be
        // hidden by a filter or a closed group): the SelectedRow setter wouldn't notify, so deactivate here.
        Home.BackgroundClicked += (_, _) => Workspace.ActivatePanoramica();
        Workspace.ExportRequested += OnWorkspaceExportRequested;
        Workspace.NewHabitRequested += OnWorkspaceNewHabitRequested;
        // Persist the light workspace session whenever tabs/active/sidebar change (SP1: no debounce).
        Workspace.Tabs.CollectionChanged += async (_, _) => await Workspace.SaveStateAsync().ConfigureAwait(true);
        Workspace.PropertyChanged += async (_, e) =>
        {
            if (e.PropertyName == nameof(WorkspaceViewModel.ActiveSubjectTab)) Home.Follow(Workspace.ActiveSubjectTab?.SubjectId);
            if (e.PropertyName is nameof(WorkspaceViewModel.ActiveSubjectTab)
                or nameof(WorkspaceViewModel.SidebarCollapsed) or nameof(WorkspaceViewModel.SidebarWidth))
                await Workspace.SaveStateAsync().ConfigureAwait(true);
            else if (e.PropertyName == nameof(WorkspaceViewModel.IsFullScreen))
                OnPropertyChanged(nameof(IsFullScreen));
            else if (e.PropertyName == nameof(WorkspaceViewModel.IsDiaryPageShown))
            {
                OnPropertyChanged(nameof(IsDiaryShown));
                OnPropertyChanged(nameof(IsTodayShown));
            }
        };
    }

    /// <summary>«Oggi» nella barra: riporta all'elenco di oggi da qualunque cosa lo copra (le Statistiche, la pagina del
    /// diario, una colonna a tutta finestra). Con l'elenco accanto a un'abitudine lo chiude e lo riapre, per darle posto; da
    /// solo è già tutta la finestra, e chiuderlo si noterebbe soltanto dopo, aprendo un'abitudine e non trovandolo più.</summary>
    [RelayCommand]
    private void ShowHome()
    {
        if (IsHomeWorkspace && Workspace.ActiveSubjectTab is null) ShowList();
        else if (IsHomeWorkspace && !Workspace.IsFocusZen) Workspace.ToggleSidebar();
        else UncoverHome();
    }

    /// <summary>Ctrl+1/2/3: chi sceglie un elenco lo vuole vedere, anche se l'aveva chiuso.</summary>
    [RelayCommand]
    private void ShowList()
    {
        UncoverHome();
        Workspace.SidebarCollapsed = false;
    }

    private void UncoverHome()
    {
        CurrentWorkspace = AppWorkspace.Home;
        Workspace.ActiveSubjectTab?.Screen.ExitFocusCommand.Execute(null);
    }

    // Lo schermo intero è della pagina che si guarda: andando altrove finisce.
    partial void OnCurrentWorkspaceChanged(AppWorkspace value)
    {
        if (value != AppWorkspace.Home) Workspace.ActiveSubjectTab?.Screen.LeaveFullScreen();
    }

    /// <summary>F11, solo con un diario davanti.</summary>
    [RelayCommand]
    private void ToggleFullScreen()
    {
        if (IsHomeWorkspace) Workspace.ActiveSubjectTab?.Screen.ToggleFullScreenCommand.Execute(null);
    }

    /// <summary>Ctrl+Maiusc+B, solo con un diario davanti.</summary>
    [RelayCommand]
    private void ToggleDiaryBar()
    {
        if (IsHomeWorkspace) Workspace.ActiveSubjectTab?.Screen.ToggleDiaryBarCommand.Execute(null);
    }

    private async void OnDiaryChosen(object? sender, DiaryChoice diary)
    {
        try { await OpenDiaryAsync(diary.Id, diary.Name).ConfigureAwait(true); }
        catch (System.Exception ex) { System.Diagnostics.Debug.WriteLine($"OnDiaryChosen failed: {ex}"); }
    }

    private async void OnDiaryCreated(object? sender, Guid id)
    {
        try
        {
            await Home.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
            await OpenDiaryAsync(id, ResolveTitle(id, WorkspaceTabKind.Habit)).ConfigureAwait(true);
        }
        catch (System.Exception ex) { System.Diagnostics.Debug.WriteLine($"OnDiaryCreated failed: {ex}"); }
    }

    /// <summary>La pagina del diario sul giorno di oggi; una scrittura lasciata a metà su un altro giorno resta dov'è.</summary>
    private async Task OpenDiaryAsync(Guid id, string name)
    {
        CurrentWorkspace = AppWorkspace.Home;
        await Workspace.OpenSubjectAsync(id, WorkspaceTabKind.Habit, name).ConfigureAwait(true);
        if (Workspace.Tabs.FirstOrDefault(t => t.SubjectId == id)?.Screen is not { HasNode: true } screen) return;
        if (screen.SelectedDay != screen.CurrentDay && !screen.HasWritingInProgress)
            await screen.SelectDayAsync(screen.CurrentDay).ConfigureAwait(true);
        screen.OpenDiaryPage();
    }

    /// <summary>Ctrl+W: chiude la scheda che si sta guardando; dalle Statistiche le schede non si vedono, e non se ne chiude una.</summary>
    [RelayCommand]
    private void CloseTab()
    {
        if (IsHomeWorkspace) Workspace.CloseActiveTabCommand.Execute(null);
    }

    /// <summary>Title-bar ☰: show/hide the left icon ribbon.</summary>
    [RelayCommand]
    private void ToggleRibbon() => RibbonCollapsed = !RibbonCollapsed;

    [RelayCommand]
    private async Task ShowChartsAsync()
    {
        CurrentWorkspace = AppWorkspace.Charts;
        await Charts.LoadAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task ShowBackupHistoryAsync()
    {
        CurrentWorkspace = AppWorkspace.BackupHistory;
        await BackupHistory.LoadAsync();
    }

    [RelayCommand] private async Task BackupCreateAsync() => await _backupLauncher.ShowBackupAsync().ConfigureAwait(true);
    [RelayCommand] private async Task BackupRestoreAsync() => await _backupLauncher.ShowRestoreAsync().ConfigureAwait(true);
    [RelayCommand] private Task BackupSettingsAsync() => _settingsLauncher.ShowAsync(SettingsCategoryId.Backup);
    [RelayCommand] private Task ShowSettingsAsync() => _settingsLauncher.ShowAsync();

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        await Home.LoadCommand.ExecuteAsync(null);
        // After Home.Rows is populated so the title resolver can name persisted subjects.
        await Workspace.RestoreStateAsync(ResolveTitle, ct).ConfigureAwait(true);
        await TimerStatusBar.LoadAsync(ct).ConfigureAwait(true);
    }

    private string ResolveTitle(Guid id, WorkspaceTabKind kind)
        => Home.Rows.FirstOrDefault(r => r.HabitNodeId == id)?.Name ?? string.Empty;

    [RelayCommand]
    private void Quit() => _lifetime.Shutdown();

    private async void OnHomePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // async void event handler: a transient failure (e.g. a DB hiccup) must not escape as an
        // unobserved exception → DispatcherUnhandledException → crash (CR15).
        try
        {
            if (e.PropertyName != nameof(HomeViewModel.SelectedRow)) return;
            // La Home rifà le righe a ogni registrazione, cambio di giorno o filtro e rimette la sua scelta (anche su una riga sola
            // rimasta da due, GIO-11), e segue la scheda che si guarda: non è l'utente che apre. La schermata davanti resta quella,
            // e sul suo giorno; una ricerca che nasconde la riga non la chiude.
            if (Home.IsRestoringSelection) { _selectedSubject = Home.SelectedRow?.HabitNodeId; return; }
            if (Home.SelectedRow is not { } row) { _selectedSubject = null; Workspace.ActivatePanoramica(); return; }
            if (!row.CanOpen) return;
            var recording = Home.RecordRequestedFor == row.HabitNodeId;
            var opened = recording || _selectedSubject != row.HabitNodeId;
            _selectedSubject = row.HabitNodeId;
            // Ctrl+N dalle Statistiche: ciò che l'utente ha appena creato si mostra, non resta dietro.
            CurrentWorkspace = AppWorkspace.Home;
            await Workspace.OpenSubjectAsync(row.HabitNodeId, KindOf(row), row.Name).ConfigureAwait(true);
            if (opened) await LandOnHomeDayAsync(row, recording).ConfigureAwait(true);
        }
        catch (System.Exception ex) { System.Diagnostics.Debug.WriteLine($"OnHomePropertyChanged failed: {ex}"); }
    }

    private Guid? _selectedSubject;

    /// <summary>Dopo un'apertura fatta dall'utente dalla Home (onda "Giornata", A1; GIO-6): vince il giorno della Home,
    /// oggi compreso. Unica eccezione: una schermata con una scrittura in corso su un altro giorno (bozza del diario, nota
    /// del giorno non salvata) resta dov'è, senza domande. Se l'utente aveva chiesto di registrare, la schermata mette davanti
    /// dove si fa, sul giorno su cui si trova. Un gruppo resta su oggi, come la sua Panoramica.</summary>
    private async Task LandOnHomeDayAsync(HomeRowViewModel row, bool recording)
    {
        if (row.IsGroup) return;
        if (Workspace.Tabs.FirstOrDefault(t => t.SubjectId == row.HabitNodeId)?.Screen is not { HasNode: true } screen) return;
        var day = row.RecordDay ?? screen.CurrentDay;
        if (screen.SelectedDay != day && !screen.HasWritingInProgress) await screen.SelectDayAsync(day).ConfigureAwait(true);
        if (recording) screen.StartRecording();
    }

    private static WorkspaceTabKind KindOf(HomeRowViewModel row)
        => row.IsGroup ? WorkspaceTabKind.Group : WorkspaceTabKind.Habit;

    // Clic sulla riga già scelta: la sua schermata torna davanti, se nel frattempo se n'era aperta un'altra, e sul giorno
    // della Home (GIO-6).
    private async void OnSelectedRowClicked(object? sender, Guid habitNodeId)
    {
        try
        {
            if (Home.SelectedRow is not { CanOpen: true } row || row.HabitNodeId != habitNodeId) return;
            await Workspace.OpenSubjectAsync(habitNodeId, KindOf(row), row.Name).ConfigureAwait(true);
            await LandOnHomeDayAsync(row, recording: false).ConfigureAwait(true);
        }
        catch (System.Exception ex) { System.Diagnostics.Debug.WriteLine($"OnSelectedRowClicked failed: {ex}"); }
    }

    // "+" on a habit whose row is already selected, or Enter on the selected row: SelectedRow won't change, so pin
    // the subject in the workspace to keep it from being replaced by the next preview.
    private async void OnHabitActivationRequested(object? sender, Guid habitNodeId)
    {
        try
        {
            if (Home.Rows.FirstOrDefault(r => r.HabitNodeId == habitNodeId) is not { CanOpen: true } row) return;
            // Letto prima di ogni await: vale solo mentre la Home alza l'evento. Invio apre, non registra.
            var recording = Home.RecordRequestedFor == habitNodeId;
            await Workspace.OpenSubjectAsync(habitNodeId, KindOf(row), row.Name, pin: true).ConfigureAwait(true);
            await LandOnHomeDayAsync(row, recording).ConfigureAwait(true);
        }
        catch (System.Exception ex) { System.Diagnostics.Debug.WriteLine($"OnHabitActivationRequested failed: {ex}"); }
    }

    // New group from ＋Nuova▾: open it as a pinned tab (Configura auto-opens per-tab in Task 2).
    private async void OnHomeGroupCreated(object? sender, Guid id)
    {
        try
        {
            var row = Home.Rows.FirstOrDefault(r => r.HabitNodeId == id);
            if (row is null) return;
            await Workspace.OpenSubjectAsync(id, KindOf(row), row.Name, pin: true).ConfigureAwait(true);
            // Un gruppo nuovo si apre su Configura (decisione 7 di F2b): e' li' che si rinomina e si ricolora.
            if (Workspace.Tabs.FirstOrDefault(t => t.SubjectId == id) is { } tab) await tab.Screen.OpenConfiguraForSubjectAsync().ConfigureAwait(true);
        }
        catch (System.Exception ex) { System.Diagnostics.Debug.WriteLine($"OnHomeGroupCreated failed: {ex}"); }
    }

    // Il nome lo dice la schermata: la riga della Home può non esserci (gruppo chiuso, filtro) o avere ancora quello vecchio.
    private async void OnWorkspaceExportRequested(object? sender, SubjectTabViewModel tab)
    {
        try
        {
            await _exportLauncher.ShowForNodeAsync(tab.SubjectId, tab.Screen.Name, tab.Kind == WorkspaceTabKind.Group).ConfigureAwait(true);
        }
        catch (System.Exception ex) { System.Diagnostics.Debug.WriteLine($"OnWorkspaceExportRequested failed: {ex}"); }
    }

    private async void OnWorkspaceNewHabitRequested(object? sender, Guid groupId)
    {
        try { await Home.OpenNewHabitInAsync(groupId).ConfigureAwait(true); }
        catch (System.Exception ex) { System.Diagnostics.Debug.WriteLine($"OnWorkspaceNewHabitRequested failed: {ex}"); }
    }

    /// <summary>Apre la scheda dell'abitudine e la porta sul giorno richiesto, salvo scrittura in corso.</summary>
    public async Task OpenHabitAtDayAsync(Guid habitNodeId, string title, DateOnly day)
    {
        CurrentWorkspace = AppWorkspace.Home;
        await Workspace.OpenSubjectAsync(habitNodeId, WorkspaceTabKind.Habit, title).ConfigureAwait(true);
        if (Workspace.Tabs.FirstOrDefault(t => t.SubjectId == habitNodeId)?.Screen is not { HasNode: true } screen)
            return;
        if (screen.SelectedDay != day && !screen.HasWritingInProgress)
            await screen.SelectDayAsync(day).ConfigureAwait(true);
    }
}
