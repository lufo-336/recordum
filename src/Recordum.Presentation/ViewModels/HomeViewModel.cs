using System.Globalization;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.HomeRow;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Quick;

namespace Recordum.Presentation.ViewModels;

public sealed partial class HomeViewModel : ObservableObject, IRowSelectionHost, IDisposable
{
    private readonly IHabitTreeQueryService _query;
    private readonly IHabitNodeService _nodes;
    private readonly IPurgeService _purge;
    private readonly IConfirmationDialog? _confirm;
    private readonly IHabitTemplatePickerLauncher? _launcher;
    private readonly QuickActionHandlerSelector? _quickActions;
    private readonly IHabitUiPrefsService? _uiPrefs;
    private readonly IStreakAggregator? _streaks;
    private readonly IClock? _clock;
    private readonly IResetTimeResolver? _resetTimes;
    private readonly HomeClockTicker _clockTicker;
    private readonly HomeRowsPreference? _rowsPreference;
    private readonly ITagService? _tags;
    private Dictionary<Guid, HabitUiPrefs> _prefsByNode = new();
    private Dictionary<Guid, string> _tagNames = new();
    private IReadOnlyList<Tag> _availableTags = Array.Empty<Tag>();
    private IReadOnlyList<HomeTreeRow> _lastFetched = Array.Empty<HomeTreeRow>();
    private bool _suppressRebuild;
    private readonly HashSet<Guid> _collapsedGroupIds = [];
    private readonly HashSet<Guid> _closedWhileFinding = [];

    /// <summary>Si cerca qualcosa (testo, tag, tipo). «Nascondi le fatte» no: si tiene acceso tutto il giorno.</summary>
    private bool IsFinding => !string.IsNullOrWhiteSpace(SearchText) || !TagFilter.IsEmpty || !TypeFilter.IsEmpty;

    /// <summary>I gruppi chiusi in ciò che si vede adesso. Mentre si cerca sono tutti aperti, o ciò che si è trovato non si vedrebbe; chi
    /// ne chiude uno lo chiude per quella ricerca, e dopo tornano com'erano.</summary>
    private HashSet<Guid> ClosedGroups => IsFinding ? _closedWhileFinding : _collapsedGroupIds;

    private HashSet<Guid>? _found;   // ciò che si è trovato, senza i gruppi che ci portano; null quando non si cerca
    private bool _rebuilding;
    private readonly HashSet<Guid> _selectedIds = [];
    private Guid? _selectionAnchor;
    private bool _syncingSelection;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDayHeader))]
    [NotifyCanExecuteChangedFor(nameof(PreviousDayCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextDayCommand))]
    private HomeTab _activeTab = HomeTab.Active;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDayHeader))]
    [NotifyPropertyChangedFor(nameof(ShowsTools))]
    private HomeState _state = HomeState.Loading;

    public bool ShowsTools => State is HomeState.Loaded or HomeState.NoResults;
    [ObservableProperty] private string? _errorMessage;

    [ObservableProperty] private ImmutableHashSet<HabitType> _typeFilter = ImmutableHashSet<HabitType>.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTagFilterOn))]
    private ImmutableHashSet<Guid> _tagFilter = ImmutableHashSet<Guid>.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTagOptions))]
    private IReadOnlyList<HomeTagOption> _tagOptions = Array.Empty<HomeTagOption>();
    [ObservableProperty] private string? _activeTagName;
    [ObservableProperty] private bool _hideCompletedToday;

    public bool HasTagOptions => TagOptions.Count > 1;
    public bool IsTagFilterOn => !TagFilter.IsEmpty;

    // Il giorno dell'app risolto all'ultimo caricamento; null senza orologio o se il confine non si legge.
    private DayBoundary? _appDay;
    private DateOnly? _today;

    /// <summary>Il giorno corrente della Home, in giorni fa: 0 = oggi. Sta dentro la finestra di 14 giorni già caricata.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOnToday))]
    [NotifyPropertyChangedFor(nameof(SelectedDay))]
    [NotifyCanExecuteChangedFor(nameof(PreviousDayCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextDayCommand))]
    private int _daysBack;

    /// <summary>Il giorno più vecchio che si può scegliere: lo imposta la vista (colonne visibili − 1).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviousDayCommand))]
    private int _maxDaysBack = 13;

    public bool IsOnToday => DaysBack == 0;

    /// <summary>Il giorno scelto, nel calendario dell'app.</summary>
    public DateOnly SelectedDay => _today?.AddDays(-DaysBack) ?? default;

    /// <summary>"Oggi", o il giorno scelto ("Lunedì 9 novembre"); in Archivio e Cestino il nome della scheda.</summary>
    [ObservableProperty] private string _title = Strings.Home_Title_Today;

    /// <summary>Accanto al titolo: oggi la data lunga ("mercoledì 28 ottobre"), su un giorno passato "ieri" / "3 giorni fa".</summary>
    [ObservableProperty] private string _dateLabel = string.Empty;

    /// <summary>Le stesse due in breve, per una colonna stretta: «Mer 21 ott» e «mer 28 ott». Null dove non c'è un giorno da accorciare.</summary>
    [ObservableProperty] private string? _titleBrief;
    [ObservableProperty] private string? _dateBrief;

    /// <summary>"4 di 9": le abitudini non archiviate fatte nel giorno scelto sul totale.</summary>
    [ObservableProperty] private string _dayCountText = string.Empty;

    /// <summary>La fascia sotto la testa su un giorno passato; null su oggi.</summary>
    [ObservableProperty] private string? _pastDayBanner;

    /// <summary>L'intestazione dei giorni sopra le strisce: 14 celle dal più vecchio, l'ultima è oggi.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDayHeader))]
    private ImmutableArray<DayHeaderCell> _dayHeader = ImmutableArray<DayHeaderCell>.Empty;

    /// <summary>La striscia più lunga fra le righe visibili: quante celle dell'intestazione mostrare.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDayHeader))]
    private int _maxVisibleStripLength;

    /// <summary>L'intestazione dei giorni: solo fra le Attive, con le righe caricate, una striscia e il giorno risolto.</summary>
    public bool ShowDayHeader => State == HomeState.Loaded && ActiveTab == HomeTab.Active
        && MaxVisibleStripLength > 0 && !DayHeader.IsDefaultOrEmpty;
    [ObservableProperty] private string? _searchText;
    [ObservableProperty] private HomeSort _sortOption = HomeSort.Manual;

    [ObservableProperty] private HomeRowViewModel? _selectedRow;

    /// <summary>La versione delle righe scelta in Impostazioni › Aspetto: segue la preferenza senza riavvio. Senza
    /// preferenza (WPF) vale Larga.</summary>
    [ObservableProperty] private HomeRows _rowsStyle = HomeRows.Comfortable;

    public ObservableCollection<HomeRowViewModel> Rows { get; } = new();

    /// <summary>Top-level rows for the hierarchical view (the frame around group children
    /// requires children to render INSIDE the group template). Built by Rebuild alongside
    /// the flat Rows, which stays the source of truth for selection/shift/drag.</summary>
    public ObservableCollection<HomeRowViewModel> Roots { get; } = new();

    public IReadOnlyList<HomeSort> AvailableSorts { get; } =
        new[] { HomeSort.Manual, HomeSort.Name, HomeSort.LastCompletion };

    public HomeViewModel(
        IHabitTreeQueryService query,
        IHabitNodeService nodes,
        IPurgeService purge,
        IHabitTemplatePickerLauncher? launcher = null,
        QuickActionHandlerSelector? quickActions = null,
        IEventBus? events = null,
        IHabitUiPrefsService? uiPrefs = null,
        IStreakAggregator? streaks = null,
        IClock? clock = null,
        IResetTimeResolver? resetTimes = null,
        ITickSourceFactory? ticks = null,
        HomeRowsPreference? rows = null,
        ITagService? tags = null,
        QuickActionOptions? quickOptions = null,
        IConfirmationDialog? confirm = null)
    {
        _confirm = confirm;
        _sessionToggleFromHome = quickOptions?.SessionTimerFromHome == true;
        _query = query;
        _nodes = nodes;
        _purge = purge;
        _launcher = launcher;
        _quickActions = quickActions;
        _uiPrefs = uiPrefs;
        _streaks = streaks;
        _clock = clock;
        _resetTimes = resetTimes;
        _clockTicker = new HomeClockTicker(ticks);
        _rowsPreference = rows;
        _tags = tags;
        if (rows is not null)
        {
            RowsStyle = rows.Current;
            rows.Changed += OnRowsPreferenceChanged;
        }

        // Any completion change (quick-action, detail QuickAdd, retroactive, edit, delete) must
        // refresh the row indicators (sparkline / completed-today); a habit edit (name/color/icon
        // in Configura) must refresh the row's name and accent. The bus is the single signal source.
        // SubscribeOnUi marshals onto the UI dispatcher: the bus invokes handlers on the publisher's
        // thread (quick-action handlers record with ConfigureAwait(false)), so events can arrive off
        // the UI thread, and OnRowsInvalidated touches Rows (an ObservableCollection bound to the view).
        Track(events?.SubscribeOnUi(WellKnownEvents.CompletionRecorded, OnRowsInvalidated));
        Track(events?.SubscribeOnUi(WellKnownEvents.CompletionUpdated, OnRowsInvalidated));
        Track(events?.SubscribeOnUi(WellKnownEvents.CompletionDeleted, OnRowsInvalidated));
        Track(events?.SubscribeOnUi(WellKnownEvents.HabitUpdated, OnRowsInvalidated));
        // Abstinence (U9) records no completion, so none of the above ever fires for a resistance
        // habit: the row kept a live clock running on a period that had already closed (W2V-6).
        Track(events?.SubscribeOnUi(WellKnownEvents.AbstinenceStarted, OnRowsInvalidated));
        Track(events?.SubscribeOnUi(WellKnownEvents.AbstinenceLapsed, OnRowsInvalidated));
        Track(events?.SubscribeOnUi(WellKnownEvents.AbstinencePeriodDeleted, OnRowsInvalidated));
        // TEL5-1: sia il telefono sia il computer mostrano ▶/■ e il cronometro vivo sulle righe delle sessioni.
        Track(events?.SubscribeOnUi(WellKnownEvents.TimerStarted, OnRowsInvalidated));
        Track(events?.SubscribeOnUi(WellKnownEvents.TimerPaused, OnRowsInvalidated));
        Track(events?.SubscribeOnUi(WellKnownEvents.TimerResumed, OnRowsInvalidated));
        Track(events?.SubscribeOnUi(WellKnownEvents.TimerStopped, OnRowsInvalidated));
        // Impostazioni › Generale: con un altro inizio della giornata "oggi" può essere un altro giorno.
        Track(events?.SubscribeOnUi(WellKnownEvents.AppDayStartChanged, OnRowsInvalidated));
        // «Unisci» in sottofondo: ciò che portano gli altri dispositivi entra senza passare dai servizi, quindi senza altri eventi.
        Track(events?.SubscribeOnUi(WellKnownEvents.AppDataMerged, OnRowsInvalidated));
    }

    private readonly bool _sessionToggleFromHome;

    /// <summary>Senza la dialog «Elimina definitivamente» non farebbe niente, in silenzio (lo controlla il test della composizione).</summary>
    internal bool CanAsk => _confirm is not null;

    /// <summary>Un tocco sulla riga ha creato qualcosa che si può annullare (spunta, +1, sessione fermata, periodo
    /// iniziato): sul telefono apre "Annulla" per 5 s (spec §10.1). Il computer non lo ascolta.</summary>
    public event EventHandler<UndoableActionEventArgs>? UndoableActionExecuted;

    // GIO-11: sul telefono la Home si butta con la sua pagina; Dispose rilascia queste sottoscrizioni al bus.
    private readonly List<IDisposable> _subscriptions = [];
    private bool _disposed;

    private void Track(IDisposable? subscription)
    {
        if (subscription is not null) _subscriptions.Add(subscription);
    }

    private void OnRowsInvalidated(EventEnvelope env) => _ = ReloadPreservingSelectionAsync();

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (_disposed) return;
        State = HomeState.Loading;
        ErrorMessage = null;
        try
        {
            _lastFetched = ActiveTab == HomeTab.Trash
                ? await _query.GetTrashTreeAsync()
                : await _query.GetHomeTreeAsync();
            await PrefetchPrefsAsync();
            await ResolveAppDayAsync();
            await LoadTagsAsync();
            Rebuild();
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            State = HomeState.Error;
            DetachRows();
            Rows.Clear();
        }
    }

    /// <summary>Il giorno dell'app (<c>daily_reset_time</c>), risolto una volta per caricamento. Senza orologio resta null
    /// (superfici di design, test).</summary>
    private async Task ResolveAppDayAsync()
    {
        if (_clock is null) return;
        try
        {
            _appDay = _resetTimes is null
                ? DayBoundary.Utc
                : await _resetTimes.GetAppDayBoundaryAsync().ConfigureAwait(true);
            var today = _appDay.Today(_clock);
            // Il giorno è cambiato con la Home aperta: si torna a oggi, o "ieri" diventerebbe un altro giorno senza dirlo.
            if (_today is { } before && before != today) SetDaysBackQuietly(0);
            _today = today;
        }
        catch (Exception)
        {
            // Un confine del giorno che non si legge non spegne la Home: le righe si vedono, l'intestazione no (review M-6).
            _appDay = null;
            _today = null;
            SetDaysBackQuietly(0);
        }
    }

    // Per chi ricostruisce subito dopo: senza il Rebuild di OnDaysBackChanged.
    private void SetDaysBackQuietly(int value)
    {
        _suppressRebuild = true;
        try { DaysBack = value; }
        finally { _suppressRebuild = false; }
    }

    private void SetTagFilterQuietly(ImmutableHashSet<Guid> value)
    {
        _suppressRebuild = true;
        try { TagFilter = value; }
        finally { _suppressRebuild = false; }
    }

    private async Task LoadTagsAsync()
    {
        if (_tags is null)
        {
            _availableTags = Array.Empty<Tag>();
            _tagNames = new();
        }
        else
        {
            try
            {
                var all = await _tags.ListAsync().ConfigureAwait(true);
                var used = new HashSet<Guid>();
                foreach (var row in _lastFetched)
                {
                    if (row.TagIds.IsDefaultOrEmpty) continue;
                    foreach (var id in row.TagIds) used.Add(id);
                }
                var names = new Dictionary<Guid, string>(all.Count);
                var available = new List<Tag>();
                foreach (var t in all)
                {
                    names[t.Id] = t.Name;
                    if (used.Contains(t.Id)) available.Add(t);
                }
                _tagNames = names;
                _availableTags = available;
            }
            catch (Exception)
            {
                // Un servizio dei tag che fallisce lascia la Home caricata e senza menu (come ResolveAppDayAsync).
                _availableTags = Array.Empty<Tag>();
                _tagNames = new();
            }
        }

        if (!TagFilter.IsEmpty && !TagFilter.All(id => _availableTags.Any(t => t.Id == id)))
            SetTagFilterQuietly(ImmutableHashSet<Guid>.Empty);

        RefreshTagOptions();
    }

    private void RefreshTagOptions()
    {
        var opts = new List<HomeTagOption>(_availableTags.Count + 1)
        {
            new(null, Strings.Home_TagMenu_All, TagFilter.IsEmpty),
        };
        foreach (var t in _availableTags)
            opts.Add(new HomeTagOption(t.Id, t.Name, TagFilter.Contains(t.Id)));
        TagOptions = opts;

        // Un filtro su un tag che non è più fra le opzioni lo svuota LoadTagsAsync: il nome c'è sempre.
        ActiveTagName = _availableTags.FirstOrDefault(t => TagFilter.Contains(t.Id))?.Name;
    }

    private bool CanChangeDay => ActiveTab == HomeTab.Active && _today is not null;
    private bool CanGoToPreviousDay() => CanChangeDay && DaysBack < MaxDaysBack;
    private bool CanGoToNextDay() => CanChangeDay && DaysBack > 0;

    // Execute non consulta CanExecute: la guardia sta anche dentro.
    [RelayCommand(CanExecute = nameof(CanGoToPreviousDay))]
    private void PreviousDay() { if (CanGoToPreviousDay()) DaysBack++; }

    [RelayCommand(CanExecute = nameof(CanGoToNextDay))]
    private void NextDay() { if (CanGoToNextDay()) DaysBack--; }

    [RelayCommand]
    private void SelectDay(int daysBack) { if (CanChangeDay) DaysBack = Math.Clamp(daysBack, 0, Math.Max(0, MaxDaysBack)); }

    [RelayCommand]
    private void BackToToday() => DaysBack = 0;

    // Cambiare giorno non rilegge il database: le righe si rifanno da _lastFetched.
    partial void OnDaysBackChanged(int value) { if (!_suppressRebuild) RebuildPreservingSelection(); }

    // La finestra si stringe: il giorno scelto resta fra le colonne che si vedono.
    partial void OnMaxDaysBackChanged(int value) { if (DaysBack > value) DaysBack = Math.Max(0, value); }

    /// <summary>Il battito della Home: se il giorno dell'app è cambiato, si ricarica (e il caricamento riporta a oggi).</summary>
    private void CheckDayRollover()
    {
        if (_appDay is null || _clock is null || _today is null || _appDay.Today(_clock) == _today) return;
        _clockTicker.Clear();   // il ricaricamento registra di nuovo: senza, un caricamento lento ne farebbe partire uno al secondo
        _ = ReloadPreservingSelectionAsync();
    }

    [RelayCommand]
    private async Task SwitchTabAsync(HomeTab tab)
    {
        if (ActiveTab == tab) return;
        ActiveTab = tab;
        ResetFilters();
        SelectedRow = null;
        await LoadAsync();
        RestoreSelection([]);   // la riga di ciò che si guarda, se era nascosta e in questo elenco c'è
    }

    /// <summary>Un clic sulla riga già scelta: <see cref="SelectedRow"/> non cambia, ma è un gesto dell'utente e la
    /// schermata aperta torna sul giorno della Home (GIO-6).</summary>
    public event EventHandler<Guid>? SelectedRowClicked;

    [RelayCommand]
    private void SelectRow(HomeRowViewModel? row)
    {
        if (row is not null && ReferenceEquals(row, SelectedRow)) SelectedRowClicked?.Invoke(this, row.HabitNodeId);
        else SelectedRow = row;
    }

    /// <summary>↓ (A2): la riga dopo quella scelta; senza una riga scelta, la prima. In fondo si resta in fondo.</summary>
    public void SelectNext() => SelectByStep(1);

    /// <summary>↑ (A2): la riga prima; senza una riga scelta, l'ultima.</summary>
    public void SelectPrevious() => SelectByStep(-1);

    private void SelectByStep(int step)
    {
        if (Rows.Count == 0) return;
        // Con più righe scelte si parte dall'ancora, come Maiusc+clic.
        var current = SelectedRow ?? (HasMultiSelection ? Rows.FirstOrDefault(r => r.HabitNodeId == _selectionAnchor) : null);
        var at = current is null ? -1 : Rows.IndexOf(current);
        SelectedRow = Rows[at < 0 ? (step > 0 ? 0 : Rows.Count - 1) : Math.Clamp(at + step, 0, Rows.Count - 1)];
    }

    /// <summary>Dalla casella di ricerca all'elenco: la prima riga trovata. I gruppi che portano lì non contano.</summary>
    public void SelectFirstFound()
    {
        if (Rows.FirstOrDefault(r => _found?.Contains(r.HabitNodeId) != false) is { } row) SelectedRow = row;
    }

    /// <summary>Invio (A2): apre e fissa la scheda della riga scelta. Non è una richiesta di registrare.</summary>
    public void ActivateSelected()
    {
        if (SelectedRow is { } row) HabitActivationRequested?.Invoke(this, row.HabitNodeId);
    }

    public bool HasMultiSelection => _selectedIds.Count > 1;

    /// <summary>File-manager selection (spec §C.1): plain=single, Ctrl=toggle, Shift=range from anchor.</summary>
    public void SelectInteractive(HomeRowViewModel row, bool ctrl, bool shift)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (shift && _selectionAnchor is { } anchorId
                  && Rows.FirstOrDefault(r => r.HabitNodeId == anchorId) is { } anchorRow)
        {
            var from = Rows.IndexOf(anchorRow);
            var to = Rows.IndexOf(row);
            _selectedIds.Clear();
            foreach (var r in Rows.Skip(Math.Min(from, to)).Take(Math.Abs(to - from) + 1))
                _selectedIds.Add(r.HabitNodeId);
        }
        else if (ctrl)
        {
            if (!_selectedIds.Remove(row.HabitNodeId)) _selectedIds.Add(row.HabitNodeId);
            _selectionAnchor = row.HabitNodeId;
        }
        else
        {
            _selectedIds.Clear();
            _selectedIds.Add(row.HabitNodeId);
            _selectionAnchor = row.HabitNodeId;
        }
        ApplySelectionToRows();
        SyncSelectedRowFromSet();
    }

    /// <summary>Esc with 2+ selected, or tab switches: back to no selection (spec §C.1).</summary>
    public void ClearSelection()
    {
        _selectedIds.Clear();
        _selectionAnchor = null;
        ApplySelectionToRows();
        SyncSelectedRowFromSet();
    }

    private void ApplySelectionToRows()
    {
        foreach (var r in Rows) r.IsSelected = _selectedIds.Contains(r.HabitNodeId);
        OnPropertyChanged(nameof(HasMultiSelection));
    }

    // SelectedRow is the single-selection API the workspace tracks: non-null only when
    // exactly one row is selected. The guard stops the setter's partial from clobbering the set.
    private void SyncSelectedRowFromSet()
    {
        _syncingSelection = true;
        try
        {
            SelectedRow = _selectedIds.Count == 1
                ? Rows.FirstOrDefault(r => _selectedIds.Contains(r.HabitNodeId))
                : null;
        }
        finally { _syncingSelection = false; }
    }

    public async Task<bool> TryBulkAsync(HomeRowViewModel origin, RowBulkAction action)
    {
        ArgumentNullException.ThrowIfNull(origin);
        if (!HasMultiSelection || !origin.IsSelected) return false;
        var back = action is RowBulkAction.Restore or RowBulkAction.Unarchive;
        var ids = Rows.Where(r => r.IsSelected).Select(r => back ? r.BringBackTarget : r.HabitNodeId).Distinct().ToList();
        // Un «no» chiude il gesto e lascia la scelta com'era.
        if (action == RowBulkAction.Purge
            && !await HomeRowViewModel.ConfirmPurgeAsync(_confirm, Strings.Home_Confirm_PurgeManyMessage, ids.Count)) return true;
        foreach (var id in ids)
        {
            switch (action)
            {
                case RowBulkAction.Archive: await _nodes.SetArchivedAsync(id, true); break;
                case RowBulkAction.Unarchive: await _nodes.SetArchivedAsync(id, false); break;
                case RowBulkAction.SoftDelete: await _nodes.SoftDeleteAsync(id); break;
                case RowBulkAction.Restore: await _nodes.RestoreAsync(id); break;
                case RowBulkAction.Purge: await _purge.PurgeSubtreeAsync(id); break;
            }
        }
        ClearSelection();
        await LoadAsync();
        return true;
    }

    /// <summary>Bulk move from drag-drop: moves every selected row, skipping cyclic targets (spec §C.3).</summary>
    public async Task<bool> TryBulkMoveAsync(HomeRowViewModel origin, Guid? newParentId)
    {
        ArgumentNullException.ThrowIfNull(origin);
        if (!HasMultiSelection || !origin.IsSelected) return false;
        var ids = Rows.Where(r => r.IsSelected).Select(r => r.HabitNodeId).ToList();
        foreach (var id in ids)
        {
            try { await _nodes.MoveAsync(id, newParentId); }
            catch (Exception ex) when (ex is CyclicHabitNodeMoveException or HabitNodeNotFoundException or HabitNodeAlreadySoftDeletedException)
            { /* skip this row: cyclic, or the node/parent vanished from a concurrent reload/cleanup (CR16) */ }
        }
        ClearSelection();
        await LoadAsync();
        return true;
    }

    /// <summary>
    /// Applies a resolved drop: bulk selection → reparent in blocco (existing semantics);
    /// single row → MoveAndReorderAsync. A fine-grained reorder (anchor != null) forces
    /// Manual sort so the new order is visible and sticks.
    /// </summary>
    public async Task ApplyDropAsync(HomeRowViewModel src, DropPlan plan)
    {
        if (await TryBulkMoveAsync(src, plan.Parent))
            return; // bulk path reparents and reloads by itself

        try
        {
            await _nodes.MoveAndReorderAsync(src.HabitNodeId, plan.Parent, plan.Anchor, plan.PlaceAfter);
        }
        catch (Exception ex) when (ex is CyclicHabitNodeMoveException or HabitNodeNotFoundException or HabitNodeAlreadySoftDeletedException)
        {
            // Cyclic move, or the dragged node / target parent was removed by a concurrent reload or
            // cleanup between the drag and the drop — the drop is a no-op instead of crashing the
            // process out of the async-void OnDrop handler (CR16).
            return;
        }

        // A fine-grained reorder (anchor != null) forces Manual sort so the new order is visible.
        // We suppress the setter's Rebuild because it would sort the *stale* _lastFetched snapshot
        // (MoveAndReorderAsync wrote the new SortOrder to the DB, not to that cache); the reload
        // below re-fetches so the fresh order actually shows. Onto-group append just reloads.
        if (plan.Anchor is not null && SortOption != HomeSort.Manual)
        {
            _suppressRebuild = true;
            SortOption = HomeSort.Manual;
            _suppressRebuild = false;
        }
        await LoadCommand.ExecuteAsync(null);
    }

    /// <summary>Selects a node by id, expanding any collapsed ancestor so its row is visible.</summary>
    public void SelectById(Guid id)
    {
        var byId = _lastFetched.ToDictionary(r => r.HabitNodeId);
        var changed = false;
        if (byId.TryGetValue(id, out var row))
            foreach (var group in AncestorsOf(row, byId)) changed |= ClosedGroups.Remove(group.HabitNodeId);
        if (changed) Rebuild();
        SelectedRow = Rows.FirstOrDefault(r => r.HabitNodeId == id);
    }

    partial void OnSelectedRowChanged(HomeRowViewModel? oldValue, HomeRowViewModel? newValue)
    {
        if (!_syncingSelection)
        {
            // Direct assignment (tree click plumbing, SelectById, deselects) = single selection.
            _selectedIds.Clear();
            if (newValue is not null)
            {
                _selectedIds.Add(newValue.HabitNodeId);
                _selectionAnchor = newValue.HabitNodeId;
            }
        }
        ApplySelectionToRows();
    }

    [RelayCommand]
    private async Task OpenNewHabitAsync()
    {
        if (_launcher is null) return;
        var newId = await _launcher.PickAsync(_createIn ?? ResolveCreationParentId());
        if (newId is { } id) await ShowCreatedAsync(id);
    }

    /// <summary>Come «Nuova», ma dentro questo gruppo, qualunque riga sia scelta: lo chiede la sua pagina.</summary>
    public async Task OpenNewHabitInAsync(Guid groupId)
    {
        if (OpenNewHabitCommand.IsRunning) return;
        _createIn = groupId;
        try { await OpenNewHabitCommand.ExecuteAsync(null); }
        finally { _createIn = null; }
    }

    private Guid? _createIn;

    /// <summary>Ciò che l'utente ha appena creato si vede, ed è scelto: dall'archivio e dal cestino si torna alle attive, una ricerca
    /// finisce, i gruppi che lo contengono si aprono.</summary>
    private async Task ShowCreatedAsync(Guid id)
    {
        ++_reloadGeneration;   // un ricaricamento partito con il selettore aperto porta la vecchia selezione: qui vince la nuova
        if (ActiveTab != HomeTab.Active)
        {
            ActiveTab = HomeTab.Active;
            ResetFilters();
        }
        else
        {
            StopFinding();
        }
        await LoadAsync();
        SelectById(id);
    }

    // ＋Nuova▾ context: group selected → inside it; habit selected → sibling; nothing → root. Dentro un gruppo archiviato o
    // cestinato non si vedrebbe.
    private Guid? ResolveCreationParentId() => ActiveTab != HomeTab.Active ? null : SelectedRow switch
    {
        null => null,
        { IsGroup: true } row => row.HabitNodeId,
        var row => row.ParentId,
    };

    [RelayCommand]
    private async Task CreateGroupAsync()
    {
        var id = await _nodes.CreateAsync(new HabitNode
        {
            NodeType = NodeType.Group,
            Name = Strings.Editor_Default_NewGroup,
            Color = "#808080",
            ParentId = ResolveCreationParentId(),
        });
        await ShowCreatedAsync(id);
        GroupCreated?.Invoke(this, id);
    }

    [RelayCommand]
    private Task RetryAsync() => LoadAsync();

    [RelayCommand]
    private void ToggleTypeFilter(HabitType type) =>
        TypeFilter = TypeFilter.SymmetricExcept(new[] { type });

    [RelayCommand]
    private void FilterByTag(Guid? id) =>
        TagFilter = id is { } g ? ImmutableHashSet.Create(g) : ImmutableHashSet<Guid>.Empty;

    partial void OnTypeFilterChanged(ImmutableHashSet<HabitType> value) => OnFindingChanged();
    partial void OnTagFilterChanged(ImmutableHashSet<Guid> value)
    {
        RefreshTagOptions();
        OnFindingChanged();
    }
    partial void OnHideCompletedTodayChanged(bool value) { if (!_suppressRebuild) RebuildPreservingSelection(); }
    partial void OnSearchTextChanged(string? value) => OnFindingChanged();

    private void OnFindingChanged()
    {
        _closedWhileFinding.Clear();
        if (!_suppressRebuild) RebuildPreservingSelection();
    }
    partial void OnSortOptionChanged(HomeSort value) { if (!_suppressRebuild) RebuildPreservingSelection(); }

    [RelayCommand]
    private void ClearFilters()
    {
        StopFinding();
        _suppressRebuild = true;
        try { HideCompletedToday = false; }
        finally { _suppressRebuild = false; }
        RebuildPreservingSelection();
    }

    /// <summary>Toglie ciò che si cercava, senza rifare le righe.</summary>
    private void StopFinding()
    {
        _suppressRebuild = true;
        try
        {
            SearchText = null;
            TypeFilter = ImmutableHashSet<HabitType>.Empty;
            TagFilter = ImmutableHashSet<Guid>.Empty;
        }
        finally { _suppressRebuild = false; }
    }

    private void ResetFilters()
    {
        StopFinding();
        _suppressRebuild = true;
        try
        {
            HideCompletedToday = false;
            SortOption = HomeSort.Manual;
            DaysBack = 0;   // cambiare scheda riporta a oggi
        }
        finally
        {
            _suppressRebuild = false;
        }
    }

    private int _reloadGeneration;
    private async Task ReloadPreservingSelectionAsync()
    {
        // Overlapping bus events (completion/note/habit) fire fire-and-forget reloads. Without a guard
        // two reloads interleave Rebuild + selection on the same Rows; the stale one must not re-apply
        // its selection over the newer reload's result (CR18 — HabitScreen/Detail already do this).
        if (_disposed) return;
        var generation = ++_reloadGeneration;
        var keep = _selectedIds.ToList();
        await LoadAsync();
        if (generation != _reloadGeneration) return;
        var target = _selectedIds.SetEquals(keep) ? keep : _selectedIds.ToList();
        RestoreSelection(target);
        // Archiviata, o tolta dall'archivio, mentre la si guardava: in questo elenco non c'è più, e si torna all'elenco. Per una
        // cestinata non serve: la sua scheda si chiude da sé.
        var archived = IsArchived(_shown);
        var moved = _shownArchived is { } before && archived is { } now && now != before;
        _shownArchived = archived;
        if (moved) ClickBackground();
    }

    private void RebuildPreservingSelection()
    {
        var keep = _selectedIds.ToList();
        Rebuild();
        RestoreSelection(keep);
    }

    private Guid? _shown;
    private bool? _shownArchived;

    private bool? IsArchived(Guid? id) => id is { } shown && _lastFetched.FirstOrDefault(r => r.HabitNodeId == shown) is { } row
        ? IsInArchive(row, _lastFetched.ToDictionary(r => r.HabitNodeId))
        : null;

    /// <summary>L'abitudine che si guarda accanto all'elenco (la scheda davanti), o null. L'elenco la segue: è la sua la riga scelta,
    /// se si vede. Una scelta di più righe finisce solo quando si va su un'altra scheda. Non è un'apertura dell'utente: chi
    /// ascolta lo sa da <see cref="IsRestoringSelection"/>.</summary>
    public void Follow(Guid? shown)
    {
        _shown = shown;
        _shownArchived = IsArchived(shown);
        if (shown is null ? _selectedIds.Count != 1 : _selectedIds.Count == 1 && SelectedRow?.HabitNodeId == shown) return;
        RestoreSelection(shown is { } id ? [id] : []);
        if (SelectedRow is { } row) _selectionAnchor = row.HabitNodeId;
    }

    private void RestoreSelection(List<Guid> keep)
    {
        _selectedIds.Clear();
        foreach (var id in keep.Where(id => Rows.Any(r => r.HabitNodeId == id)))
            _selectedIds.Add(id);
        // Nascosta da una ricerca o da un gruppo chiuso, e poi tornata: è ancora quella che si guarda.
        if (_selectedIds.Count == 0 && _shown is { } shown && Rows.Any(r => r.HabitNodeId == shown)) _selectedIds.Add(shown);
        ApplySelectionToRows();
        IsRestoringSelection = true;
        try { SyncSelectedRowFromSet(); }
        finally { IsRestoringSelection = false; }
    }

    /// <summary>Vero mentre la Home rimette la selezione dopo aver rifatto le righe (un filtro, una ricarica) o segue la scheda che si
    /// guarda: il cambio di <see cref="SelectedRow"/> che ne segue non è un'apertura dell'utente (GIO-11). Come <see cref="RecordRequestedFor"/>,
    /// l'host lo legge in modo sincrono dentro il cambio.</summary>
    public bool IsRestoringSelection { get; private set; }

    // A row mutated its membership/position (delete/archive/restore/purge/move/pin).
    private async void OnRowChanged(object? sender, EventArgs e) => await ReloadPreservingSelectionAsync();

    /// <summary>Raised when the user requests recording on a habit whose row is already selected, or presses Enter
    /// on the selected row. Setting <see cref="SelectedRow"/> would be a no-op, so the host must (re)open and pin the
    /// workspace tab explicitly. Carries the habit node id to open; <see cref="RecordRequestedFor"/> tells the two apart.</summary>
    public event EventHandler<Guid>? HabitActivationRequested;

    /// <summary>Raised after a group is created via the ＋New menu (host opens Configura for rename).</summary>
    public event EventHandler<Guid>? GroupCreated;

    /// <summary>Empty-space click in the tree: ask the host to return to the full-width Home (Model A).</summary>
    public event EventHandler? BackgroundClicked;

    /// <summary>Empty-space click in the tree (Model A): deselect any row AND signal a return to the
    /// full-width Home. Fires even when no row is selected: the active tab's row can be hidden by a filter or a closed
    /// group, and then <see cref="SelectedRow"/> is already null.</summary>
    public void ClickBackground()
    {
        SelectedRow = null;
        BackgroundClicked?.Invoke(this, EventArgs.Empty);
    }

    private void OnRowQuickActionExecuted(object? sender, QuickActionExecutedEventArgs e)
    {
        // recorded == true: the completion fires a bus event that refreshes the list
        // (see OnCompletionEvent) — nothing to do here.
        // recorded == false: one-click recording doesn't apply (State/Resistance/Journal),
        // so open the detail and let the user record the value via the QuickAdd panel.
        if (_disposed || sender is not HomeRowViewModel row) return;
        if (e.Result.Undo is not null)
            UndoableActionExecuted?.Invoke(this, new UndoableActionEventArgs(row.HabitNodeId, row.Name, e.Result));
        // Una riga già buttata da un ricaricamento non apre niente (GIO-11).
        if (e.Recorded || !Rows.Contains(row)) return;
        RecordRequestedFor = row.HabitNodeId;
        try
        {
            if (SelectedRow == row)
                // already selected → the SelectedRow setter won't notify; ask the host to (re)open.
                HabitActivationRequested?.Invoke(this, row.HabitNodeId);
            else
                SelectedRow = row;
        }
        finally { RecordRequestedFor = null; }
    }

    /// <summary>L'abitudine il cui log rapido ha appena risposto "non da qui" (serve la schermata). Vale solo mentre la
    /// Home alza il cambio di <see cref="SelectedRow"/> che ne segue: l'host lo legge lì, in modo sincrono, per
    /// distinguere "voglio registrare" da "ho selezionato la riga".</summary>
    public Guid? RecordRequestedFor { get; private set; }

    // GIO-11: una riga buttata (ricaricamento, errore, Dispose) non tocca più la Home. Resta solo l'esito di un tocco
    // ancora in volo: la sua registrazione stessa ricarica la lista prima che il tocco finisca, e senza l'esito l'Annulla
    // andrebbe perso (onda 5). OnRowQuickActionExecuted ignora le righe buttate per tutto il resto.
    private void DetachRows()
    {
        foreach (var old in Rows)
        {
            old.Changed -= OnRowChanged;
            old.ExpandToggled -= OnRowExpandToggled;
        }
    }

    private void Rebuild()
    {
        // Un caricamento in volo quando la Home è stata buttata non ricostruisce righe iscritte a lei.
        if (_disposed) return;
        DetachRows();
        Rows.Clear();
        Roots.Clear();
        var fetched = _lastFetched.ToDictionary(r => r.HabitNodeId);
        var tabRows = (ActiveTab switch
        {
            HomeTab.Active => _lastFetched.Where(r => !IsInArchive(r, fetched)),
            HomeTab.Archived => _lastFetched.Where(r => IsInArchive(r, fetched)),
            _ => _lastFetched,
        }).ToList();
        var tabHasRows = tabRows.Count > 0;
        var byId = tabRows.ToDictionary(r => r.HabitNodeId);
        IEnumerable<HomeTreeRow> q = tabRows;
        if (!TypeFilter.IsEmpty)
            q = q.Where(r => r.HabitType.HasValue && TypeFilter.Contains(r.HabitType.Value));
        if (!TagFilter.IsEmpty)
            q = q.Where(r => !r.TagIds.IsDefaultOrEmpty && r.TagIds.Any(TagFilter.Contains));
        // Chi scrive un nome sa che cosa cerca: una fatta si trova anche mentre le fatte sono nascoste.
        if (HideCompletedToday && ActiveTab == HomeTab.Active && string.IsNullOrWhiteSpace(SearchText))
            q = q.Where(r => r.IsFreeSchedule || !GroupProgress.IsDoneOn(r, GroupProgress.CellBack(r, DaysBack, _clock)));
        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            bool Named(HomeTreeRow r) => TextSearch.Finds(SearchText, r.Name);
            q = q.Where(r => Named(r)
                || (!r.TagIds.IsDefaultOrEmpty && r.TagIds.Any(id =>
                    _tagNames.TryGetValue(id, out var tagName) && TextSearch.Finds(SearchText, tagName)))
                // Un gruppo trovato per nome si apre su ciò che contiene.
                || AncestorsOf(r, byId).Any(Named));
        }
        _found = IsFinding ? q.Select(r => r.HabitNodeId).ToHashSet() : null;
        if (_found is { } found)
        {
            // L'elenco parte da ciò che non sta in nessun gruppo: senza i gruppi che ci portano, ciò che si è trovato dentro non si vedrebbe.
            var kept = found.Concat(found.SelectMany(id => AncestorsOf(byId[id], byId)).Select(r => r.HabitNodeId)).ToHashSet();
            q = tabRows.Where(r => kept.Contains(r.HabitNodeId));
        }
        _rebuilding = true;
        _clockTicker.Clear();
        if (_today is not null) _clockTicker.Register(CheckDayRollover);
        try
        {
            var parentStack = new List<HomeRowViewModel>();
            var ordered = OrderHierarchically(q.ToList()).ToList();
            var frames = FrameSlicesOf(ordered);
            for (var i = 0; i < ordered.Count; i++)
            {
                var (row, level) = ordered[i];
                _prefsByNode.TryGetValue(row.HabitNodeId, out var prefs);
                var vm = new HomeRowViewModel(row, level, _nodes, _purge, prefs, _streaks, _clock, DaysBack, _confirm)
                {
                    BroughtBackWith = ActiveTab == HomeTab.Active ? null : AncestorsOf(row, byId).LastOrDefault(),
                    RecordDay = DaysBack == 0 ? null : SelectedDay,
                    FrameSlices = frames[i],
                    CurrentTab = ActiveTab,
                    IsExpanded = !ClosedGroups.Contains(row.HabitNodeId),
                    SessionToggleFromHome = _sessionToggleFromHome,
                };
                if (_quickActions is not null) vm.AttachQuickActionSelector(_quickActions);
                if (vm.IsResistanceClock || vm.IsSessionClock) _clockTicker.Register(vm.RefreshClock);
                if (vm.TracksDayLag) _clockTicker.Register(vm.RefreshDayLag);
                vm.Changed += OnRowChanged;
                vm.QuickActionExecuted += OnRowQuickActionExecuted;
                vm.ExpandToggled += OnRowExpandToggled;
                vm.AttachSelectionHost(this);
                Rows.Add(vm);

                // Hierarchy mirror: level 0 → Roots, deeper rows → parent's Children.
                while (parentStack.Count > level) parentStack.RemoveAt(parentStack.Count - 1);
                if (level == 0) Roots.Add(vm);
                else parentStack[level - 1].Children.Add(vm);
                if (parentStack.Count == level) parentStack.Add(vm);
            }
        }
        finally { _rebuilding = false; }
        ApplyDayProgress();
        RefreshHead();
        MaxVisibleStripLength = Rows.Count == 0 ? 0 : Rows.Max(r => r.StripCells.Length);
        var hasActiveFilters = !string.IsNullOrWhiteSpace(SearchText)
            || !TypeFilter.IsEmpty
            || !TagFilter.IsEmpty
            || HideCompletedToday;
        State = Rows.Count > 0 ? HomeState.Loaded
            : tabHasRows && hasActiveFilters ? HomeState.NoResults
            : HomeState.Empty;
        ApplySelectionToRows();
        _ = FillKeyFiguresAsync();
    }

    /// <summary>"3 di 5" dei gruppi e il "4 di 9" della testa, nel giorno scelto: le abitudini non archiviate, non solo
    /// le righe visibili, così il filtro "fatte" non cambia il conto.</summary>
    private void ApplyDayProgress()
    {
        var byParent = _lastFetched.Where(r => !r.IsArchived).ToLookup(r => r.ParentId);
        bool IsDone(HomeTreeRow r) => GroupProgress.IsDoneOn(r, GroupProgress.CellBack(r, DaysBack, _clock));
        foreach (var vm in Rows.Where(r => r.IsGroup))
        {
            var (done, total) = GroupProgress.Count(byParent, vm.HabitNodeId, IsDone);
            vm.SetGroupProgress(done, total);
        }
        var (dayDone, dayTotal) = GroupProgress.Count(byParent, null, IsDone);
#pragma warning disable CA1863 // stringa localizzata, una volta per ricostruzione
        DayCountText = ActiveTab == HomeTab.Active && dayTotal > 0
            ? string.Format(CultureInfo.CurrentCulture, Strings.Home_Group_Progress, dayDone, dayTotal)
            : string.Empty;
#pragma warning restore CA1863
    }

    private static string Capital(string text) => char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..];

    /// <summary>La testa della Home dal giorno scelto: titolo, data, fascia e i 14 giorni dell'intestazione. Non legge
    /// niente: senza il giorno dell'app resta "Oggi" e basta.</summary>
    private void RefreshHead()
    {
        var culture = CultureInfo.CurrentCulture;

        var onActive = ActiveTab == HomeTab.Active;
        var selected = onActive && _today is not null && DaysBack > 0 ? DayText.Long(SelectedDay) : null;
        Title = ActiveTab switch
        {
            HomeTab.Archived => Strings.Home_Tab_Archived,
            HomeTab.Trash => Strings.Home_Tab_Trash,
            _ => selected is null ? Strings.Home_Title_Today : Capital(selected),
        };
        TitleBrief = selected is null ? null : Capital(DayText.Weekday(SelectedDay));
        DateBrief = onActive && DaysBack == 0 && _today is { } now ? DayText.Weekday(now) : null;
#pragma warning disable CA1863 // stringhe localizzate, una volta per ricostruzione
        DateLabel = !onActive || _today is not { } today ? string.Empty
            : DaysBack == 0 ? DayText.Long(today)
            : DaysBack == 1 ? Strings.Home_Day_Yesterday
            : string.Format(culture, Strings.Home_Day_DaysAgo, DaysBack);
        PastDayBanner = selected is null ? null : string.Format(culture, Strings.Home_PastDay_Banner, selected);
#pragma warning restore CA1863

        if (_today is { } t)
        {
            var cells = ImmutableArray.CreateBuilder<DayHeaderCell>(14);
            for (var back = 13; back >= 0; back--)
            {
                var day = t.AddDays(-back);
                var name = day.ToDateTime(TimeOnly.MinValue).ToString("ddd", culture);
                cells.Add(new DayHeaderCell(
                    back == 0 ? Strings.Home_StripHeader_Today : name,
                    culture.TextInfo.ToLower(name[..1]), DayText.Long(day), back, back == 0, back == DaysBack));
            }
            DayHeader = cells.MoveToImmutable();
        }
        else DayHeader = ImmutableArray<DayHeaderCell>.Empty;

        OnPropertyChanged(nameof(SelectedDay));
        PreviousDayCommand.NotifyCanExecuteChanged();
        NextDayCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Loads per-node presentation prefs for the current fetch, once, into a lookup the
    /// synchronous Rebuild reads. No-op when no prefs service is wired (design surfaces, tests).</summary>
    private async Task PrefetchPrefsAsync()
    {
        if (_uiPrefs is null) { _prefsByNode = new(); return; }
        var ids = _lastFetched.Where(r => r.HabitType is not null)
            .Select(r => r.HabitNodeId).Distinct().ToList();
        var pairs = await Task.WhenAll(ids.Select(async id => (id, prefs: await _uiPrefs.GetAsync(id))));
        _prefsByNode = pairs.ToDictionary(p => p.id, p => p.prefs);
    }

    /// <summary>Fills the off-critical-path key figures (streak) for the current rows in parallel,
    /// after render. Mirrors the CR24 Task.WhenAll async-fill pattern; never blocks the initial build.</summary>
    private async Task FillKeyFiguresAsync()
    {
        if (_streaks is null || _clock is null) return;
        var rows = Rows.Where(r => r.KeyFigureKind == KeyFigureKind.Streak).ToList();
        if (rows.Count == 0) return;

        // L'unico punto WPF che carica N abitudini insieme: il confine si risolve in BATCH. Con la
        // versione singola qui tornerebbero N cascate reset_time, una per riga.
        // Senza resolver il confine e DayBoundary.Utc, cioe l identita: e il comportamento pre-R9,
        // e tiene in piedi i test che costruiscono la Home senza quel servizio.
        var appDay = _resetTimes is null
            ? DayBoundary.Utc
            : await _resetTimes.GetAppDayBoundaryAsync().ConfigureAwait(true);
        var boundaries = _resetTimes is null
            ? new Dictionary<Guid, DayBoundary>()
            : (IReadOnlyDictionary<Guid, DayBoundary>)await _resetTimes
                .GetDayBoundariesAsync(rows.Select(r => r.HabitNodeId).ToList())
                .ConfigureAwait(true);
        await Task.WhenAll(rows.Select(r => r.LoadKeyFigureAsync(
            boundaries.TryGetValue(r.HabitNodeId, out var b) ? b : appDay)));
    }

    // Il conto ferma un gruppo che contenesse sé stesso: dati rovinati, ma l'elenco si deve aprire.
    private static IEnumerable<HomeTreeRow> AncestorsOf(HomeTreeRow row, Dictionary<Guid, HomeTreeRow> byId)
    {
        var left = byId.Count;
        for (var up = row.ParentId; left-- > 0 && up is { } id && byId.TryGetValue(id, out var parent); up = parent.ParentId) yield return parent;
    }

    // Un gruppo archiviato si porta dietro ciò che contiene: dalla Home sparisce, e nell'archivio è sotto di lui.
    private static bool IsInArchive(HomeTreeRow row, Dictionary<Guid, HomeTreeRow> byId)
        => row.IsArchived || AncestorsOf(row, byId).Any(r => r.IsArchived);

    private IEnumerable<(HomeTreeRow Row, int Level)> OrderHierarchically(IReadOnlyList<HomeTreeRow> rows)
    {
        // Archivio e Cestino hanno anche ciò che da solo è finito lì. In Home chi ha il gruppo nel cestino (lo può portare l'unione)
        // parte dal primo livello: è vivo, e altrove non si vedrebbe.
        var listed = (ActiveTab == HomeTab.Active ? _lastFetched : rows).Select(r => r.HabitNodeId).ToHashSet();
        var byParent = rows.ToLookup(r => r.ParentId);
        var roots = ApplySort(rows.Where(r => r.ParentId is not { } parent || !listed.Contains(parent)).ToList())
            .OrderByDescending(r => r.PinScope == PinScope.Global)
            .ThenByDescending(r => r.PinScope == PinScope.Local)
            .ToList();

        foreach (var root in roots)
            foreach (var pair in WalkSubtree(root, 0, byParent))
                yield return pair;
    }

    /// <summary>For each row of the display order, the frames of the expanded groups that cross it.
    /// A group has a frame when the next row is one of its descendants (collapsed groups have none:
    /// their children are not in the order); the frame ends at the last row before the next row at
    /// its level or above.</summary>
    private static IReadOnlyList<GroupFrameSlice>[] FrameSlicesOf(List<(HomeTreeRow Row, int Level)> ordered)
    {
        var result = new IReadOnlyList<GroupFrameSlice>[ordered.Count];
        var open = new List<(int Level, string ColorHex, int Start)>();
        for (var i = 0; i < ordered.Count; i++)
        {
            var (row, level) = ordered[i];
            while (open.Count > 0 && open[^1].Level >= level) open.RemoveAt(open.Count - 1);
            var nextLevel = i + 1 < ordered.Count ? ordered[i + 1].Level : 0;
            if (row.HabitType is null && nextLevel > level) open.Add((level, row.ColorHex, i));
            result[i] = open.Count == 0
                ? []
                : open.Select(f => new GroupFrameSlice(f.Level, f.ColorHex, f.Start == i, f.Level >= nextLevel)).ToArray();
        }
        return result;
    }

    // ▾/▸ toggle: track the collapsed set and rebuild the visible rows. The guard skips
    // the notifications fired by the IsExpanded initializer while Rebuild constructs rows.
    private void OnRowExpandToggled(object? sender, EventArgs e)
    {
        if (_rebuilding || sender is not HomeRowViewModel row || !row.IsGroup) return;
        if (row.IsExpanded) ClosedGroups.Remove(row.HabitNodeId);
        else ClosedGroups.Add(row.HabitNodeId);
        RebuildPreservingSelection();
    }

    private IEnumerable<(HomeTreeRow Row, int Level)> WalkSubtree(HomeTreeRow node, int level, ILookup<Guid?, HomeTreeRow> byParent)
    {
        yield return (node, level);
        if (ClosedGroups.Contains(node.HabitNodeId)) yield break;
        var children = byParent[node.HabitNodeId].ToList();
        var sortedChildren = ApplySort(children)
            .OrderByDescending(c => c.PinScope == PinScope.Local)
            .ToList();
        foreach (var c in sortedChildren)
            foreach (var pair in WalkSubtree(c, level + 1, byParent))
                yield return pair;
    }

    private IEnumerable<HomeTreeRow> ApplySort(IReadOnlyList<HomeTreeRow> rows) => SortOption switch
    {
        HomeSort.Name => rows.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase),
        HomeSort.LastCompletion => rows.OrderByDescending(r => r.LastCompletionAt ?? DateTime.MinValue),
        HomeSort.Manual => rows.OrderBy(r => r.SortOrder).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase),
        _ => rows,
    };

    private void OnRowsPreferenceChanged(object? sender, EventArgs e) => RowsStyle = _rowsPreference!.Current;

    /// <summary>Stops the shared Home clock ticker so it stops ticking and can be collected; the Home is transient and the
    /// rows preference a singleton, so it also lets go of that.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var subscription in _subscriptions) subscription.Dispose();
        _subscriptions.Clear();
        DetachRows();
        _clockTicker.Dispose();
        if (_rowsPreference is not null) _rowsPreference.Changed -= OnRowsPreferenceChanged;
    }
}

/// <summary>Un tocco annullabile dalla Home: l'abitudine (col nome per il toast) e l'esito del tocco.</summary>
public sealed class UndoableActionEventArgs(Guid habitNodeId, string habitName, QuickActionResult result) : EventArgs
{
    public Guid HabitNodeId { get; } = habitNodeId;
    public string HabitName { get; } = habitName;
    public QuickActionResult Result { get; } = result ?? throw new ArgumentNullException(nameof(result));
}
