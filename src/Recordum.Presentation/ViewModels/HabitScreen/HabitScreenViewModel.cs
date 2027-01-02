using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.HabitScreen.Calendar;
using Recordum.Presentation.ViewModels.HabitScreen.Detail;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Recordum.Presentation.ViewModels.HabitScreen.Notes;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.Core.Time;
using Recordum.Presentation.ViewModels.HabitScreen.Today;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.HabitScreen;

/// <summary>
/// The habit screen: the workspace shell shown for one selected <see cref="Node"/>. It owns the set of
/// toggleable side-by-side columns (Panoramica, Diario, Cronologia, Dettaglio, Note, Configura),
/// tracks which are open (persisted per user), and gates each by applicability to the current subject
/// type (e.g. Diario is journal-only; Panoramica is groups-only) and by focus mode.
///
/// <para>It also composes the child column ViewModels (calendar, quick-add, records list, detail,
/// notes, editor) and keeps them coherent: when a mutation happens — a completion (via the
/// <see cref="Recordum.Plugins.Contracts.Hosting.IEventBus"/>) or an abstinence Start/Lapse/Delete
/// (which writes no completion, so it signals through a <c>Changed</c> event) — the relevant columns
/// are reloaded. This class is large by design (it is the coordinator); the real work lives in the
/// child ViewModels it owns.</para>
/// </summary>
public sealed partial class HabitScreenViewModel : ObservableObject, IDisposable
{
    private readonly IHabitNodeService _nodes;
    private readonly ICompletionService _completions;
    private readonly IAbstinenceService _abstinence;
    private readonly IDiaryService _diary;
    private readonly IActiveTimerService _timers;
    private readonly INoteService _noteService;
    private readonly IMetricDefinitionService _metrics;
    private readonly IReferenceDataQueryService _refData;
    private readonly IHabitConfigService _configs;
    private readonly IClock _clock;
    private readonly IAppSettingService _appSettings;
    private readonly IHabitUiPrefsService _uiPrefs;
    private readonly IResetTimeResolver _resetTimes;
    private readonly Recordum.Core.IAttachmentService _attachments;
    private readonly IPhotoImporter _photoImporter;
    private readonly ITagService _tags;
    private readonly IOpenFileDialog _openFileDialog;
    private readonly IConfirmationDialog _confirmationDialog;
    private readonly ITickSourceFactory? _ticks;
    private readonly IEventBus _events;
    private readonly ICameraCapture? _camera;
    private readonly AbstinencePeriodListViewModel _periodList;
    private readonly List<IDisposable> _subscriptions = [];

    // ---- column workspace state (nav-model) ----

    internal const string OpenColumnsSettingKey = "ui.open_columns";
    internal const string LastClosedColumnSettingKey = "ui.last_closed_column";
    private readonly List<HabitColumn> _openOrder = [];
    private bool _restoringColumns;
    // Null until the user actually closes a column (or a persisted one is restored): a fresh subject
    // then falls back to its type default (journal → Diario) instead of a stale Cronologia.
    private HabitColumn? _lastClosedColumn;

    /// <summary>Raised when the user closes the last open view column (host deselects, spec §B.4).</summary>
    public event EventHandler? AllColumnsClosed;

    /// <summary>Test seam: raise <see cref="AllColumnsClosed"/> from tests (the screen is concrete and
    /// driving its columns to all-closed is awkward to set up).</summary>
    internal void RaiseAllColumnsClosedForTest() => AllColumnsClosed?.Invoke(this, EventArgs.Empty);

    /// <summary>Test seam: raise <see cref="ExportRequested"/> from tests.</summary>
    internal void RaiseExportRequestedForTest() => ExportRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>The Configura column's editor; owned here so the column workspace and the host
    /// window share one instance (MainWindowViewModel.Editor is a passthrough).</summary>
    public HabitEditorViewModel Editor { get; }

    /// <summary>The Panoramica column's group rollup (spec §A.2).</summary>
    public PanoramicaViewModel Panoramica { get; }

    [ObservableProperty] private bool _isCronologiaOpen;
    [ObservableProperty] private bool _isDettaglioOpen;
    [ObservableProperty] private bool _isNoteOpen;
    [ObservableProperty] private bool _isConfiguraOpen;
    [ObservableProperty] private bool _isPanoramicaOpen;
    [ObservableProperty] private bool _isDiarioOpen;

    partial void OnIsDiarioOpenChanged(bool value) { OnColumnFlag(HabitColumn.Diario, value); NotifyShowFlags(); }
    partial void OnIsCronologiaOpenChanged(bool value) { OnColumnFlag(HabitColumn.Cronologia, value); NotifyShowFlags(); }
    partial void OnIsDettaglioOpenChanged(bool value)
    {
        OnColumnFlag(HabitColumn.Dettaglio, value);
        Detail.IsOpen = value;
        if (value && !_restoringColumns) _ = LoadDetailAsync();   // ripristinando le colonne legge LoadAsync, sul soggetto nuovo
        NotifyShowFlags();
    }
    partial void OnIsNoteOpenChanged(bool value) { OnColumnFlag(HabitColumn.Note, value); NotifyShowFlags(); }
    partial void OnIsPanoramicaOpenChanged(bool value) { OnColumnFlag(HabitColumn.Panoramica, value); NotifyShowFlags(); }
    partial void OnIsConfiguraOpenChanged(bool value)
    {
        OnColumnFlag(HabitColumn.Configura, value);
        if (value && !_restoringColumns) _ = LoadEditorAsync();
        NotifyShowFlags();
    }

    private async Task LoadDetailAsync()
    {
        try { await Detail.RefreshAsync().ConfigureAwait(true); }
        catch (System.Exception ex) { FailureLog.Write("Detail load failed", ex); }
    }

    // «Imposta un obiettivo…» nel Dettaglio: si fa in Configura, con la sua sezione già aperta.
    private void OnGoalRequested(object? sender, EventArgs e)
    {
        Editor.Goal.IsExpanded = true;
        IsConfiguraOpen = true;
    }

    /// <summary>Loads the Configura column's editor for the current subject. This wiring lived in
    /// MainWindowViewModel until the workspace shell moved the column here — without it the column
    /// renders a never-loaded editor (empty name, no sections).</summary>
    private async Task LoadEditorAsync()
    {
        if (Node is null) return;
        try { await Editor.LoadAsync(Node.Id).ConfigureAwait(true); }
        catch (System.Exception ex) { FailureLog.Write("Editor load failed", ex); }
    }

    /// <summary>Focus mode (spec §3.6): when set, only this column fills the whole tab and the chip bar
    /// is hidden; <c>null</c> = normal split layout. Session-only (not persisted).</summary>
    [ObservableProperty] private HabitColumn? _focusedColumn;

    /// <summary>True while a single column is expanded to fill the tab.</summary>
    public bool IsFocusActive => FocusedColumn is not null;

    /// <summary>The chip toggle bar is hidden while a column is focused (a return affordance shows instead).</summary>
    public bool ShowChipBar => FocusedColumn is null;

    partial void OnFocusedColumnChanged(HabitColumn? value)
    {
        if (value != HabitColumn.Diario) IsFullScreen = false;
        OnPropertyChanged(nameof(IsFocusActive));
        OnPropertyChanged(nameof(ShowChipBar));
        NotifyShowFlags();
    }

    // A column is visible only when focus allows it: no focus → all open columns; focus → just that one.
    private bool FocusAllows(HabitColumn column) => FocusedColumn is null || FocusedColumn == column;

    /// <summary>⤢ header toggle: expand this column to fill the tab, or restore the split layout.</summary>
    [RelayCommand]
    private void ToggleFocus(HabitColumn column) => FocusedColumn = FocusedColumn == column ? null : column;

    /// <summary>Esc / ↩: leave focus mode (no-op when not focused).</summary>
    [RelayCommand]
    private void ExitFocus() => FocusedColumn = null;

    /// <summary>Column applicability per subject type (spec §A.1 + §3.4): groups get
    /// Panoramica/Note/Configura; the ✎ Diario pane is journal-habits only; Panoramica is groups-only.</summary>
    internal static bool IsColumnApplicable(HabitColumn column, NodeType nodeType, HabitType? habitType)
    {
        if (nodeType == NodeType.Group)
            return column is HabitColumn.Panoramica or HabitColumn.Note or HabitColumn.Configura;
        if (column == HabitColumn.Panoramica) return false;
        if (column == HabitColumn.Diario) return habitType == HabitType.Journal;
        return true; // Cronologia, Dettaglio, Note, Configura
    }

    private bool _journalHasQuickNotes;

    // Note su un diario: solo se ha già note libere (Task 13). Il resto lo dice la regola per tipo.
    private bool IsColumnApplicable(HabitColumn column, HabitNode node) =>
        IsColumnApplicable(column, node.NodeType, node.HabitType)
        && !(column == HabitColumn.Note && node.HabitType == HabitType.Journal && !_journalHasQuickNotes);

    private bool IsColumnApplicable(HabitColumn column) => Node is not null && IsColumnApplicable(column, Node);

    // Column visibility = open flag AND applicability to the current subject, so the open
    // set survives habit↔group↔journal switches intact (spec §A.1 + §3.4).
    public bool IsGroupNode => Node?.NodeType == NodeType.Group;

    /// <summary>True only for journal habits: gates the dedicated ✎ Diario chip and editor routing.</summary>
    public bool IsJournal => Node?.HabitType == HabitType.Journal;

    /// <summary>Guida il pulsante della colonna Note (nascosto sui diari senza note libere).</summary>
    public bool IsNoteColumnAvailable => IsColumnApplicable(HabitColumn.Note);

    public bool ShowPanoramica => IsPanoramicaOpen && IsColumnApplicable(HabitColumn.Panoramica) && FocusAllows(HabitColumn.Panoramica);
    public bool ShowDiario => IsDiarioOpen && IsColumnApplicable(HabitColumn.Diario) && FocusAllows(HabitColumn.Diario);
    public bool ShowCronologia => IsCronologiaOpen && IsColumnApplicable(HabitColumn.Cronologia) && FocusAllows(HabitColumn.Cronologia);
    public bool ShowDettaglio => IsDettaglioOpen && IsColumnApplicable(HabitColumn.Dettaglio) && FocusAllows(HabitColumn.Dettaglio);
    public bool ShowNote => IsNoteOpen && IsColumnApplicable(HabitColumn.Note) && FocusAllows(HabitColumn.Note);
    public bool ShowConfigura => IsConfiguraOpen && Node is not null && FocusAllows(HabitColumn.Configura);

    /// <summary>Total minimum width the open columns demand (each at <see cref="MinColumnWidth"/>).
    /// Bound to the columns Grid's MinWidth: the Grid fills the tab viewport when there is room
    /// (star-split, no leftover gap), but never shrinks below this — past it the host ScrollViewer
    /// scrolls horizontally instead of squeezing the columns (hybrid "fill-then-scroll").</summary>
    public double OpenColumnsMinWidth
    {
        get
        {
            var open = (ShowPanoramica ? 1 : 0) + (ShowDiario ? 1 : 0) + (ShowCronologia ? 1 : 0)
                     + (ShowDettaglio ? 1 : 0) + (ShowNote ? 1 : 0) + (ShowConfigura ? 1 : 0);
            return open * MinColumnWidth;
        }
    }

    private void NotifyShowFlags()
    {
        OnPropertyChanged(nameof(IsGroupNode));
        OnPropertyChanged(nameof(IsJournal));
        OnPropertyChanged(nameof(ShowTodayStrip));
        OnPropertyChanged(nameof(ShowPanoramica));
        OnPropertyChanged(nameof(ShowDiario));
        OnPropertyChanged(nameof(QuickEntryShownInDiario));
        OnPropertyChanged(nameof(ShowCronologia));
        OnPropertyChanged(nameof(ShowDettaglio));
        OnPropertyChanged(nameof(IsNoteColumnAvailable));
        OnPropertyChanged(nameof(ShowNote));
        OnPropertyChanged(nameof(NotesForColumn));
        OnPropertyChanged(nameof(ShowConfigura));
        OnPropertyChanged(nameof(OpenColumnsMinWidth));
        NotifyDiaryPage();
    }

    partial void OnNodeChanged(HabitNode? value)
    {
        NotifyShowFlags();
        NotifyQuickAddRouting();
    }

    /// <summary>Qualcuno ha chiesto questa colonna adesso (il suo pulsante, «Imposta un obiettivo…», un gruppo appena creato):
    /// la vista la porta sotto gli occhi. Le colonne ritrovate aprendo un'abitudine non lo dicono.</summary>
    public event EventHandler<HabitColumn>? ColumnOpened;

    private void OnColumnFlag(HabitColumn column, bool open)
    {
        if (open) { if (!_openOrder.Contains(column)) _openOrder.Add(column); }
        else { _openOrder.Remove(column); if (FocusedColumn == column) FocusedColumn = null; }
        if (_restoringColumns) return;
        if (open) ColumnOpened?.Invoke(this, column);
        _ = PersistOpenColumnsAsync();      // legacy global (kept warm for brand-new habits)
        _ = PersistSubjectColumnsAsync();   // per-habit prefs (the authoritative set from now on)
        if (!open)
        {
            _lastClosedColumn = column;
            _ = _appSettings.SetAsync(LastClosedColumnSettingKey, column.ToString()).AsTask();
            if (Node is not null && !CanonicalOpen().Any(c => IsColumnApplicable(c)))
                AllColumnsClosed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Opens Configura for this subject only (a new group, opened by the host for renaming): the open set is
    /// recorded in the subject's own prefs, NOT in the legacy global <c>ui.open_columns</c> that seeds every
    /// brand-new habit — an automatic open is not a user preference.</summary>
    public async Task OpenConfiguraForSubjectAsync()
    {
        if (Node is null || IsConfiguraOpen) return;
        _restoringColumns = true;
        try { IsConfiguraOpen = true; }
        finally { _restoringColumns = false; }
        ColumnOpened?.Invoke(this, HabitColumn.Configura);
        await PersistSubjectColumnsAsync().ConfigureAwait(true);
        await LoadEditorAsync().ConfigureAwait(true);
    }

    private Task PersistOpenColumnsAsync()
        => _appSettings.SetAsync(OpenColumnsSettingKey,
            string.Join(",", CanonicalOpen().Select(c => c.ToString()))).AsTask();

    /// <summary>Persists the current subject's open-column set into its own <see cref="HabitUiPrefs.OpenColumns"/>.
    /// The whole list is replaced (never mutated) because <c>OpenColumns</c> uses reference equality.</summary>
    private async Task PersistSubjectColumnsAsync()
    {
        var node = Node;
        if (node is null) return;
        var cols = CanonicalOpen().Select(c => c.ToString()).ToList();
        // UpdateAsync re-reads immediately before writing, so this can't clobber a concurrent write to
        // another field (e.g. the editor's Registration/HomeRow sections) with a stale snapshot (C2).
        await _uiPrefs.UpdateAsync(node.Id, p => p with { OpenColumns = cols }).ConfigureAwait(true);
    }

    /// <summary>Restores the open-column set for a single subject on load. Precedence:
    /// (1) the subject's own persisted <see cref="HabitUiPrefs.OpenColumns"/> — a hard replace of the set;
    /// (2) the live carry-over set from the previously shown subject when a column still applies
    ///     (preserves the old un-customized shared behaviour);
    /// (3) the legacy global <c>ui.open_columns</c> for brand-new habits with nothing carried over;
    /// (4) the per-type default (group → Panoramica §A.1, journal → Diario §3.4, else Cronologia §B.5),
    ///     preferring the last closed column when it applies.
    /// Every application runs under <see cref="_restoringColumns"/> so it never persists or fires
    /// AllColumnsClosed — only explicit user toggles do.</summary>
    internal async Task RestoreColumnsForSubjectAsync(HabitNode node, CancellationToken ct)
    {
        // (1) Per-habit prefs win: replace the open set with the subject's own applicable columns.
        var prefs = await _uiPrefs.GetAsync(node.Id, ct).ConfigureAwait(true);
        if (prefs.OpenColumns is { Count: > 0 } saved)
        {
            var cols = ParseApplicableColumns(saved, node);
            if (cols.Count > 0) { ApplyColumnSet(cols); return; }
            // saved set has nothing applicable here → fall through to the additive defaults below.
        }

        // (2) A live-carried column already applies → keep the current set as-is (additive shared behaviour).
        if (CanonicalOpen().Any(c => IsColumnApplicable(c, node)))
            return;

        // (3) Legacy global fallback (applicable subset), opened additively.
        var raw = await _appSettings.GetAsync(OpenColumnsSettingKey, ct).ConfigureAwait(true);
        var legacy = ParseApplicableColumns(
            (raw ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            node);
        if (legacy.Count > 0) { OpenColumnsAdditively(legacy); return; }

        // (4) Per-type default (prefer the last closed column when applicable).
        var fallback = node.NodeType == NodeType.Group ? HabitColumn.Panoramica
            : node.HabitType == HabitType.Journal ? HabitColumn.Diario
            : HabitColumn.Cronologia;
        var target = _lastClosedColumn is { } lc && IsColumnApplicable(lc, node) ? lc : fallback;
        OpenColumnsAdditively([target]);
    }

    private List<HabitColumn> ParseApplicableColumns(IEnumerable<string> tokens, HabitNode node)
        => tokens
            .Select(t => Enum.TryParse<HabitColumn>(t, out var c) ? c : (HabitColumn?)null)
            .Where(c => c is not null && IsColumnApplicable(c.Value, node))
            .Select(c => c!.Value)
            .ToList();

    /// <summary>Hard-replaces the open flags with <paramref name="columns"/> (closes everything else),
    /// preserving the given order in <see cref="_openOrder"/>. Runs under <see cref="_restoringColumns"/>.</summary>
    private void ApplyColumnSet(IReadOnlyList<HabitColumn> columns)
    {
        var target = columns.ToHashSet();
        _restoringColumns = true;
        try
        {
            foreach (var col in Enum.GetValues<HabitColumn>())
                if (!target.Contains(col)) SetColumnFlag(col, false);
            foreach (var col in columns) SetColumnFlag(col, true);
        }
        finally { _restoringColumns = false; }
    }

    /// <summary>Opens <paramref name="columns"/> on top of the current flags without closing anything and
    /// without persisting (guarded by <see cref="_restoringColumns"/>).</summary>
    private void OpenColumnsAdditively(IReadOnlyList<HabitColumn> columns)
    {
        _restoringColumns = true;
        try { foreach (var col in columns) SetColumnFlag(col, true); }
        finally { _restoringColumns = false; }
    }

    private IEnumerable<HabitColumn> CanonicalOpen()
    {
        if (IsDiarioOpen) yield return HabitColumn.Diario;
        if (IsCronologiaOpen) yield return HabitColumn.Cronologia;
        if (IsDettaglioOpen) yield return HabitColumn.Dettaglio;
        if (IsNoteOpen) yield return HabitColumn.Note;
        if (IsConfiguraOpen) yield return HabitColumn.Configura;
        if (IsPanoramicaOpen) yield return HabitColumn.Panoramica;
    }

    /// <summary>Restores the persisted open-column set (call once at startup, before the first load).</summary>
    public async Task RestoreOpenColumnsAsync(CancellationToken ct = default)
    {
        // Widths restore must run even when no open-column set was ever persisted.
        await RestoreColumnWidthsAsync(ct).ConfigureAwait(true);

        var lastClosed = await _appSettings.GetAsync(LastClosedColumnSettingKey, ct).ConfigureAwait(true);
        if (Enum.TryParse<HabitColumn>(lastClosed, out var lastClosedColumn))
            _lastClosedColumn = lastClosedColumn;

        var raw = await _appSettings.GetAsync(OpenColumnsSettingKey, ct).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(raw)) return;
        _restoringColumns = true;
        try
        {
            foreach (var token in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (Enum.TryParse<HabitColumn>(token, out var c))
                    SetColumnFlag(c, true);
        }
        finally { _restoringColumns = false; }
    }

    private void SetColumnFlag(HabitColumn column, bool open)
    {
        switch (column)
        {
            case HabitColumn.Diario: IsDiarioOpen = open; break;
            case HabitColumn.Cronologia: IsCronologiaOpen = open; break;
            case HabitColumn.Dettaglio: IsDettaglioOpen = open; break;
            case HabitColumn.Note: IsNoteOpen = open; break;
            case HabitColumn.Configura: IsConfiguraOpen = open; break;
            case HabitColumn.Panoramica: IsPanoramicaOpen = open; break;
        }
    }

    [RelayCommand]
    private void ToggleColumn(HabitColumn column) => SetColumnFlag(column, !CanonicalOpen().Contains(column));

    /// <summary>Esc: closes the most recently opened column.</summary>
    public void CloseLastColumn()
    {
        // L'ultima che si vede: una colonna aperta che su questo soggetto non esiste (Note su un diario) non si chiude da qui.
        var last = _openOrder.FindLastIndex(IsColumnApplicable);
        if (last >= 0) SetColumnFlag(_openOrder[last], false);
    }

    // ---- column widths (resizable via drag-thumb, spec 2026-06-11-column-resize) ----

    internal const string ColumnWidthsSettingKey = "ui.column_widths";
    internal const double MinColumnWidth = 320;
    internal const double MaxColumnWidth = 1000;

    private static double DefaultWidth(HabitColumn column) => column switch
    {
        HabitColumn.Diario => 560,
        HabitColumn.Cronologia => 460,
        HabitColumn.Dettaglio => 520,
        HabitColumn.Note => 460,
        HabitColumn.Panoramica => 460,
        _ => 480,
    };

    private static double ClampWidth(double value) => Math.Clamp(value, MinColumnWidth, MaxColumnWidth);

    // Manual properties (not [ObservableProperty]) so the setter can clamp.
    private double _cronologiaWidth = DefaultWidth(HabitColumn.Cronologia);
    public double CronologiaWidth { get => _cronologiaWidth; set => SetProperty(ref _cronologiaWidth, ClampWidth(value)); }

    private double _dettaglioWidth = DefaultWidth(HabitColumn.Dettaglio);
    public double DettaglioWidth { get => _dettaglioWidth; set => SetProperty(ref _dettaglioWidth, ClampWidth(value)); }

    private double _noteWidth = DefaultWidth(HabitColumn.Note);
    public double NoteWidth { get => _noteWidth; set => SetProperty(ref _noteWidth, ClampWidth(value)); }

    private double _configuraWidth = DefaultWidth(HabitColumn.Configura);
    public double ConfiguraWidth { get => _configuraWidth; set => SetProperty(ref _configuraWidth, ClampWidth(value)); }

    private double _panoramicaWidth = DefaultWidth(HabitColumn.Panoramica);
    public double PanoramicaWidth { get => _panoramicaWidth; set => SetProperty(ref _panoramicaWidth, ClampWidth(value)); }

    private double _diarioWidth = DefaultWidth(HabitColumn.Diario);
    public double DiarioWidth { get => _diarioWidth; set => SetProperty(ref _diarioWidth, ClampWidth(value)); }

    public double GetColumnWidth(HabitColumn column) => column switch
    {
        HabitColumn.Diario => DiarioWidth,
        HabitColumn.Cronologia => CronologiaWidth,
        HabitColumn.Dettaglio => DettaglioWidth,
        HabitColumn.Note => NoteWidth,
        HabitColumn.Panoramica => PanoramicaWidth,
        _ => ConfiguraWidth,
    };

    public void SetColumnWidth(HabitColumn column, double width)
    {
        switch (column)
        {
            case HabitColumn.Diario: DiarioWidth = width; break;
            case HabitColumn.Cronologia: CronologiaWidth = width; break;
            case HabitColumn.Dettaglio: DettaglioWidth = width; break;
            case HabitColumn.Note: NoteWidth = width; break;
            case HabitColumn.Configura: ConfiguraWidth = width; break;
            case HabitColumn.Panoramica: PanoramicaWidth = width; break;
        }
    }

    public void ResetColumnWidth(HabitColumn column) => SetColumnWidth(column, DefaultWidth(column));

    /// <summary>Called by the view at the end of a resize drag (not per-pixel).</summary>
    public Task PersistColumnWidthsAsync()
        => _appSettings.SetAsync(ColumnWidthsSettingKey,
            string.Join(",", Enum.GetValues<HabitColumn>()
                .Select(c => $"{c}={(int)Math.Round(GetColumnWidth(c))}"))).AsTask();

    private async Task RestoreColumnWidthsAsync(CancellationToken ct)
    {
        var raw = await _appSettings.GetAsync(ColumnWidthsSettingKey, ct).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(raw)) return;
        foreach (var token in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = token.Split('=', 2);
            if (parts.Length != 2) continue;
            if (!Enum.TryParse<HabitColumn>(parts[0], out var column)) continue;
            if (!double.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var width)) continue;
            if (width is < MinColumnWidth or > MaxColumnWidth) continue;   // out of range → keep default
            SetColumnWidth(column, width);
        }
    }

    [ObservableProperty] private HabitNode? _node;

    /// <summary>Il caso dell'abitudine (spec direzione visiva §6.2): null per un gruppo o senza soggetto.</summary>
    [ObservableProperty] private HabitCase? _case;

    /// <summary>Il giorno su cui registra il comando in testa: oggi, oppure quello scelto con "per un altro giorno" o con
    /// un clic sulla mappa. Un soggetto nuovo riparte da oggi.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelectedDayToday))]
    [NotifyPropertyChangedFor(nameof(SelectedDayLabel))]
    [NotifyPropertyChangedFor(nameof(SelectedDayLine))]
    private DateOnly _selectedDay;

    /// <summary>Il giorno scelto per esteso ("lunedì 27 ottobre"; di un altro anno, anche l'anno).</summary>
    public string SelectedDayLabel => DayText.Long(SelectedDay, CurrentDay);

    /// <summary>Un'astinenza ferma comincia "da" un giorno; ogni altra cosa si registra "per" un giorno.</summary>
    private bool StartsFromTheDay => QuickAdd is AbstinenceQuickAddViewModel { CanStart: true };

    /// <summary>Il collegamento che apre il calendario accanto al comando.</summary>
    public string OtherDayText => StartsFromTheDay ? Resources.Strings.Head_Abstinence_FromOtherDay : Resources.Strings.Head_OtherDay;

    /// <summary>La riga sotto il comando quando il giorno scelto non è oggi: "per lunedì 27 ottobre", "da lunedì 27 ottobre".</summary>
#pragma warning disable CA1863 // CompositeFormat caching not worth complexity for low-frequency UI string
    public string SelectedDayLine => string.Format(System.Globalization.CultureInfo.CurrentCulture,
        StartsFromTheDay ? Resources.Strings.Head_Abstinence_From : Resources.Strings.Head_RecordingFor, SelectedDayLabel);
#pragma warning restore CA1863

    private void NotifyDayWords()
    {
        OnPropertyChanged(nameof(OtherDayText));
        OnPropertyChanged(nameof(SelectedDayLine));
    }

    /// <summary>La riga sotto il nome: il programma ("Ogni giorno"). Un'astinenza non ne ha uno: dice da quando dura il periodo in
    /// corso, e niente se non ce n'è uno (lo dice già il comando).</summary>
    [ObservableProperty] private string _scheduleLabel = string.Empty;

    private async Task<string> ScheduleLineAsync(HabitNode node, HabitConfig? config, CancellationToken ct)
    {
        if (node.HabitType != HabitType.Resistance) return ScheduleText.Describe(config, System.Globalization.CultureInfo.CurrentUICulture);
        var state = await _abstinence.GetStateAsync(node.Id, ct).ConfigureAwait(true);
#pragma warning disable CA1863 // CompositeFormat caching not worth complexity for low-frequency UI string
        return state.CurrentStartedAtMs is { } startedMs
            ? string.Format(System.Globalization.CultureInfo.CurrentCulture, Resources.Strings.Abstinence_Since, DayText.ShortYear(_dayBoundary.DayOf(startedMs)))
            : string.Empty;
#pragma warning restore CA1863
    }

    private async Task RefreshScheduleLineAsync(HabitNode node)
    {
        var line = await ScheduleLineAsync(node, _config, CancellationToken.None).ConfigureAwait(true);
        if (Node?.Id == node.Id) ScheduleLabel = line;
    }

    public bool IsSelectedDayToday => SelectedDay == CurrentDay;

    /// <summary>Oggi secondo il confine dell'abitudine (il limite del selettore "per un altro giorno").</summary>
    public DateOnly CurrentDay => _dayBoundary.Today(_clock);

    private bool _selectedDayHasRecords;
    private HabitConfig? _config;

    /// <summary>I numeri della testa di un gruppo; null solo dove l'host non fornisce <see cref="IGroupHistoryQueryService"/>
    /// (la DI di core lo fornisce a entrambe le shell, WPF compresa).</summary>
    public Figures.GroupFiguresViewModel? GroupFigures { get; }

    /// <summary>Sotto il nome di un gruppo: quante abitudini contiene e a che ora comincia la sua giornata (quella del gruppo).</summary>
#pragma warning disable CA1863 // CompositeFormat non vale la pena per una stringa a bassa frequenza
    public string GroupSubtitle => string.Format(System.Globalization.CultureInfo.CurrentCulture,
        Panoramica.TotalChildren == 1 ? Resources.Strings.Group_Head_Subtitle_One : Resources.Strings.Group_Head_Subtitle, Panoramica.TotalChildren, _dayBoundary.ResetTime.ToString("t", System.Globalization.CultureInfo.CurrentCulture));

    /// <summary>"3 di 5": il numero grande in testa al gruppo.</summary>
    public string GroupProgressCount => string.Format(System.Globalization.CultureInfo.CurrentCulture,
        Resources.Strings.Home_Group_Progress, Panoramica.CompletedToday, Panoramica.TotalChildren);
#pragma warning restore CA1863

    private Task LoadFiguresAsync(CancellationToken ct)
        => Node is { } node && Case is { } @case
            ? Figures.LoadAsync(node, _config, @case, _dayBoundary, _startDay, ct)
            : Task.CompletedTask;

    /// <summary>Un evento su una figlia: rilegge il conto e l'obiettivo (Panoramica), poi i numeri che li leggono.
    /// Se nel frattempo si è cambiato soggetto, i numeri nuovi non si scrivono sopra.</summary>
    private async Task ReloadGroupAsync()
    {
        if (Node is not { NodeType: NodeType.Group } group) return;
        Editor.TemplateSaved = false;   // le figlie sono cambiate: il modello salvato non è più questo gruppo
        var generation = _loadGeneration;
        await Panoramica.LoadAsync(group, _dayBoundary, CancellationToken.None).ConfigureAwait(true);
        if (generation != _loadGeneration || Node?.Id != group.Id) return;
        await Task.WhenAll(LoadGroupFiguresAsync(CancellationToken.None), ReloadHistoryAsync(CancellationToken.None), Editor.Goal.RefreshHabitsAsync()).ConfigureAwait(true);
    }

    /// <summary>Dopo <c>Panoramica.LoadAsync</c>, che carica l'obiettivo del gruppo che il terzo numero legge.</summary>
    private Task LoadGroupFiguresAsync(CancellationToken ct)
        => GroupFigures is { } gf && Node is { NodeType: NodeType.Group } group
            ? gf.LoadAsync(group, _dayBoundary, Panoramica.Goal, ct)
            : Task.CompletedTask;

    /// <summary>"annulla" sotto il comando: il giorno scelto ha almeno una registrazione. Spento per astinenza (i periodi
    /// non sono registrazioni) e diario (la voce si toglie dalla Cronologia).</summary>
    public bool CanUndoLast => _selectedDayHasRecords && Case is not (HabitCase.Abstinence or HabitCase.Journal) && Node is not null;

    partial void OnCaseChanged(HabitCase? value) => NotifyUndo();

    public bool HasNode => Node is not null;
    public string Name => Node?.Name ?? string.Empty;

    public CompletionListViewModel CompletionList { get; }

    /// <summary>Completions recorded on the calendar-selected day, with readable field values (B12).
    /// Shown in the Abitudine tab; reloaded on day change and on completion events.</summary>
    public HabitRecordsViewModel Records { get; }

    /// <summary>L'elenco della Cronologia: le registrazioni (o i periodi) del periodo scelto, dalla più nuova.
    /// <see cref="Records"/> resta il giorno scelto.</summary>
    public HabitRecordsViewModel PeriodRecords { get; }

    /// <summary>Elenco delle sessioni del giorno selezionato per un contatore a sessioni (TEL5-1); null per gli altri tipi.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSessions))]
    private Sessions.SessionListViewModel? _sessions;

    public bool HasSessions => Sessions is not null;

    private bool _isSessionCounter;

    private void SwapSessions(Sessions.SessionListViewModel? next)
    {
        if (ReferenceEquals(Sessions, next)) return;
        Sessions?.Dispose();
        Sessions = next;
    }

    public TimerControlViewModel TimerControl { get; }
    public NotesViewModel Notes { get; }

    /// <summary>What the Note column's host binds to: the notes view-model while the column is open,
    /// null while it is closed. Adjudicates W24-Q1 — the column's <c>Visibility</c> alone did NOT keep
    /// its Markdown editor out of the visual tree (a widened tree scan found the control materialised
    /// with the column collapsed), because Collapsed only skips layout while the ContentControl still
    /// picks and builds its DataTemplate. Making the Content null is what actually stops it, exactly
    /// as <see cref="QuickAddForDiario"/> does for the Diario column (C1).</summary>
    public NotesViewModel? NotesForColumn => ShowNote ? Notes : null;
    public DetailViewModel Detail { get; }

    /// <summary>The always-visible per-type "Oggi" strip above the columns (Onda 2.2). Loaded per
    /// subject; only shown for a habit (not a group).</summary>
    public TodayStripViewModel TodayStrip { get; }

    /// <summary>I quattro numeri della testa (spec direzione visiva §6.2).</summary>
    public Figures.HabitFiguresViewModel Figures { get; }

    /// <summary>Il confine di giornata dell abitudine corrente, risolto UNA volta da LoadAsync e
    /// distribuito ai pannelli (spec R9 §3.3). Prima ogni pannello se lo ricalcolava, con tre formule
    /// diverse e una in UTC. Internal perche lo leggono i test e i pannelli caricati fuori da LoadAsync.</summary>
    internal DayBoundary CurrentDayBoundary => _dayBoundary;

    /// <summary>Il giorno che la colorazione dell'astinenza ha usato nell'ultima costruzione dei
    /// marker. Serve ai test di R10: senza poterlo leggere, "la griglia e la colorazione concordano"
    /// non e' una cosa che si possa provare.</summary>
    internal DateOnly? LastAbstinenceMarkersToday { get; private set; }

    private DayBoundary _dayBoundary = DayBoundary.Utc;

    /// <summary>The strip is present for any habit subject (even with every column closed), hidden for
    /// groups and when nothing is loaded — so a habit is never a blank landing.</summary>
    public bool ShowTodayStrip => HasNode && !IsGroupNode;

    public CalendarNavigatorViewModel Calendar { get; }

    /// <summary>Il periodo che comanda mappa e Cronologia (spec direzione visiva §6.1).</summary>
    public History.HistoryPeriodViewModel Period { get; }

    private bool _periodForGroup;

    // UX2A-1: l'inizio dell'abitudine sola e' il piu' vecchio fra creazione e prima registrazione; per un gruppo, quello di
    // GroupFiguresViewModel. Null = la creazione (host senza i servizi).
    private readonly IHabitStartQueryService? _starts;
    private readonly IHabitSeriesQueryService _series;
    private DateOnly? _startDay;
    internal bool HasStartQuery => _starts is not null;

    /// <summary>La mappa della Cronologia, che cambia forma col periodo.</summary>
    public History.HistoryMapViewModel Map { get; }

    private async void OnPeriodChanged(object? sender, EventArgs e)
    {
        try { await ReloadHistoryAsync(CancellationToken.None).ConfigureAwait(true); }
        catch (System.Exception ex) { FailureLog.Write("OnPeriodChanged failed", ex); }
    }

    /// <summary>Ricarica ciò che segue il periodo: la mappa (e, dal Task 5, l'elenco del periodo).</summary>
    private Task ReloadHistoryAsync(CancellationToken ct)
    {
        if (Node is null) return Task.CompletedTask;
        var shape = Period.Period switch
        {
            History.HistoryPeriod.Week => History.MapShape.Week,
            History.HistoryPeriod.Month => History.MapShape.Month,
            History.HistoryPeriod.All => History.MapShape.YearHeatmaps,
            _ => History.MapShape.Heatmap,
        };
        var today = _dayBoundary.Today(_clock);
        // Un gruppo: "Insieme" e la mappa del gruppo seguono lo stesso periodo.
        if (Node.NodeType == NodeType.Group)
            return Panoramica.LoadHistoryAsync(Period.From, Period.To, shape, today, ct);
        PeriodRecords.ExcludedDay = SelectedDay; // B1: il giorno scelto sta nel suo blocco, non due volte
        return Task.WhenAll(
            Map.LoadAsync(Period.From, Period.To, shape, today, SelectedDay, ct),
            PeriodRecords.ShowRangeAsync(Period.From, Period.To, ct));
    }
    public DayNoteViewModel DayNote { get; }
    public IEditorAvailability Availability { get; }

    [ObservableProperty] private QuickAddViewModelBase? _quickAdd;

    partial void OnQuickAddChanged(QuickAddViewModelBase? oldValue, QuickAddViewModelBase? newValue)
    {
        if (oldValue is IDisposable d) d.Dispose();
    }

    partial void OnQuickAddChanged(QuickAddViewModelBase? value) => NotifyQuickAddRouting();

    [ObservableProperty] private JournalQuickEntryViewModel? _journalQuickEntry;

    /// <summary>Vero quando il journal caricato ha il gesto "nota veloce". Deciso al load da
    /// ui_prefs_json; null = default del tipo = Diary.</summary>
    private bool _isQuickNoteJournal;

    // The journal markdown editor (WebView2) must be hosted by exactly one ContentControl, else two
    // editors share one VM and double-instantiate WebView2 (spec §3.5 caution): route the quick-add to
    // Diario for journals and to Cronologia otherwise, so only one host ever has non-null content.
    // La colonna Diario ospita O il composer O l'editor Markdown, mai entrambi: cosi' WebView2
    // continua a istanziarsi una volta sola (cautela spec §3.5) e su un food diary mai.
    public QuickAddViewModelBase? QuickAddForDiario => IsJournal && !_isQuickNoteJournal ? QuickAdd : null;
    public JournalQuickEntryViewModel? QuickEntryForDiario => IsJournal && _isQuickNoteJournal ? JournalQuickEntry : null;
    /// <summary>Il composer solo a colonna Diario mostrata: chiusa, non si costruisce (come Cronologia e Configura).</summary>
    public JournalQuickEntryViewModel? QuickEntryShownInDiario => ShowDiario ? QuickEntryForDiario : null;
    public QuickAddViewModelBase? QuickAddForCronologia => IsJournal ? null : QuickAdd;

    private void NotifyQuickAddRouting()
    {
        OnPropertyChanged(nameof(QuickAddForDiario));
        OnPropertyChanged(nameof(QuickEntryForDiario));
        OnPropertyChanged(nameof(QuickEntryShownInDiario));
        OnPropertyChanged(nameof(QuickAddForCronologia));
        NotifyDayWords();
    }

    public event EventHandler? ExportRequested;

    public HabitScreenViewModel(
        IHabitNodeService nodes,
        ICompletionService completions,
        IActiveTimerService timers,
        IMetricDefinitionService metrics,
        IReferenceDataQueryService refData,
        IHabitConfigService configs,
        INoteService noteService,
        IGoalService goals,
        IStreakAggregator streaks,
        IHabitSeriesQueryService series,
        IHourlyDistributionQueryService hourly,
        IAbstinenceService abstinence,
        IClock clock,
        IEventBus events,
        IEditorAvailability availability,
        IAppSettingService appSettings,
        HabitEditorViewModel editor,
        IHabitTreeQueryService tree,
        IDiaryService diary,
        IConfirmationDialog confirmationDialog,
        Recordum.Core.IAttachmentService attachments,
        IPhotoImporter photoImporter,
        ITagService tags,
        IOpenFileDialog openFileDialog,
        IHabitUiPrefsService uiPrefs,
        IResetTimeResolver resetTimes,
        ITickSourceFactory? ticks = null,
        IGroupHistoryQueryService? groupHistory = null,
        IPurgeService? purge = null,
        Quick.QuickActionHandlerSelector? quickActions = null,
        IHabitStartQueryService? starts = null,
        ICameraCapture? camera = null)
    {
        _starts = starts;
        _series = series;
        _camera = camera;
        ArgumentNullException.ThrowIfNull(appSettings);
        ArgumentNullException.ThrowIfNull(uiPrefs);
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(diary);
        ArgumentNullException.ThrowIfNull(confirmationDialog);
        ArgumentNullException.ThrowIfNull(attachments);
        ArgumentNullException.ThrowIfNull(openFileDialog);
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(completions);
        ArgumentNullException.ThrowIfNull(timers);
        ArgumentNullException.ThrowIfNull(metrics);
        ArgumentNullException.ThrowIfNull(refData);
        ArgumentNullException.ThrowIfNull(configs);
        ArgumentNullException.ThrowIfNull(noteService);
        ArgumentNullException.ThrowIfNull(goals);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(resetTimes);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(availability);
        _nodes = nodes;
        _completions = completions;
        _abstinence = abstinence;
        _diary = diary;
        _timers = timers;
        _noteService = noteService;
        _metrics = metrics;
        _refData = refData;
        _configs = configs;
        _clock = clock;
        _appSettings = appSettings;
        _uiPrefs = uiPrefs;
        _resetTimes = resetTimes;
        _attachments = attachments;
        _photoImporter = photoImporter;
        ArgumentNullException.ThrowIfNull(tags);
        _tags = tags;
        _openFileDialog = openFileDialog;
        _confirmationDialog = confirmationDialog;
        _ticks = ticks;
        _dayWatch = new Home.HomeClockTicker(ticks);
        _events = events;
        Editor = editor;
        Availability = availability;
        CompletionList = new CompletionListViewModel(completions, metrics, refData, diary);
        _periodList = new AbstinencePeriodListViewModel(abstinence, confirmationDialog, clock, ticks);
        Records = new HabitRecordsViewModel(new CompletionListViewModel(completions, metrics, refData, diary, confirmationDialog), _periodList, clock);
        PeriodRecords = new HabitRecordsViewModel(
            new CompletionListViewModel(completions, metrics, refData, diary, confirmationDialog),
            new AbstinencePeriodListViewModel(abstinence, confirmationDialog, clock, ticks), clock);
        TimerControl = new TimerControlViewModel(timers, configs, clock, ticks, events);
        Notes = new NotesViewModel(noteService, events, clock, availability, attachments, photoImporter, openFileDialog, confirmationDialog, camera);
        Detail = new DetailViewModel(goals, streaks, series, hourly, completions, metrics, refData, configs, abstinence, clock, events, ticks, starts);
        Detail.GoalRequested += OnGoalRequested;
        // Le figlie segnabili come nella Home: servono la query dei giorni del gruppo e il servizio di cestino delle righe.
        Panoramica = groupHistory is not null && purge is not null
            ? new PanoramicaViewModel(tree, goals, completions, metrics, refData, clock, nodes, purge, groupHistory,
                uiPrefs, streaks, quickActions, resetTimes, ticks, events)
            : new PanoramicaViewModel(tree, goals, completions, metrics, refData, clock);
        TodayStrip = new TodayStripViewModel(abstinence, completions, streaks, hourly, metrics, refData, goals, uiPrefs, clock, ticks, configs);
        Panoramica.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(PanoramicaViewModel.TotalChildren) or nameof(PanoramicaViewModel.CompletedToday))
            {
                OnPropertyChanged(nameof(GroupSubtitle));
                OnPropertyChanged(nameof(GroupProgressCount));
            }
        };
        GroupFigures = groupHistory is null ? null : new Figures.GroupFiguresViewModel(groupHistory, clock);
        Figures = new Figures.HabitFiguresViewModel(completions, streaks, abstinence, metrics, refData, goals, hourly, series, clock, ticks: ticks);
        // "+ Registra" / journal gestures ask the host to open the matching column.
        TodayStrip.ActionRequested += OnTodayStripAction;
        Calendar = new CalendarNavigatorViewModel(clock) { MarkerProvider = LoadMarkersAsync };
        Calendar.SelectedDateChanged += OnCalendarDateSelected;
        Period = new History.HistoryPeriodViewModel(clock);
        Period.Changed += OnPeriodChanged;
        Map = new History.HistoryMapViewModel(LoadMarkersAsync);
        Map.DaySelected += OnCalendarDateSelected;
        DayNote = new DayNoteViewModel(noteService, clock);
        _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.CompletionRecorded, OnCompletionEvent));
        _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.CompletionUpdated, OnCompletionEvent));
        _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.CompletionDeleted, OnCompletionEvent));
        _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.NoteCreated, OnNoteEvent));
        _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.NoteUpdated, OnNoteEvent));
        _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.NoteDeleted, OnNoteEvent));
        _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.HabitUpdated, OnHabitUpdatedEvent));
        _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.HabitCreated, OnTreeChanged));
        _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.HabitMoved, OnTreeChanged));
        _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.HabitDeleted, OnTreeChanged));
        // Inizia/Ricaduta/eliminazione di un periodo non scrivono registrazioni: il servizio le annuncia sempre sul bus,
        // da qualunque punto partano (Home, riga del gruppo, casella, striscia, elenchi dei periodi). È l'unico segnale
        // che ricarica la schermata, così un gesto fatto qui non la ricarica due volte (GIO-10).
        _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.AbstinenceStarted, OnAbstinenceEvent));
        _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.AbstinenceLapsed, OnAbstinenceEvent));
        _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.AbstinencePeriodDeleted, OnAbstinenceEvent));
        _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.AppDayStartChanged, OnDayStartChanged));
        _subscriptions.Add(events.SubscribeOnUi(WellKnownEvents.AppDataMerged, OnDataMerged));
    }

    public void Dispose()
    {
        _dayWatch.Dispose();
        Calendar.SelectedDateChanged -= OnCalendarDateSelected;
        Period.Changed -= OnPeriodChanged;
        Map.DaySelected -= OnCalendarDateSelected;
        Figures.Dispose();
        Panoramica.Dispose();
        TodayStrip.ActionRequested -= OnTodayStripAction;
        if (QuickAdd is IDisposable qd) qd.Dispose();
        Notes.Dispose();
        Detail.GoalRequested -= OnGoalRequested;
        Detail.Dispose();
        Records.Dispose();
        PeriodRecords.Dispose(); // anche l'elenco del periodo può avere la riga "In corso" col suo orologio
        TodayStrip.Dispose();
        TimerControl.Dispose();
        SwapSessions(null);
        foreach (var s in _subscriptions) s.Dispose();
        _subscriptions.Clear();
    }

    // Bumped on every LoadAsync. Selecting/deselecting habits fires overlapping async loads
    // (OnHomePropertyChanged is async void with no cancellation); a stale load that resumes after
    // a newer one must not clobber state or dereference a Node the newer load already nulled.
    private int _loadGeneration;

    // Il battito che si accorge del giorno nuovo, e il giorno che per la schermata è «oggi» da quando si è caricata.
    private readonly Home.HomeClockTicker _dayWatch;
    private DateOnly _shownToday;

    /// <summary>Il computer resta acceso la notte: passata la mezzanotte (o l'ora in cui comincia la giornata
    /// dell'abitudine) chi era su oggi passa al giorno nuovo, sennò il pulsante registrerebbe su ieri senza dirlo. Un giorno
    /// scelto a mano e un testo a metà restano dove sono, e la schermata dice quale giorno è.</summary>
    private async void CheckDayRollover()
    {
        try
        {
            if (Node is not { } node || CurrentDay == _shownToday) return;
            var before = _shownToday;
            _shownToday = CurrentDay;   // prima di ogni attesa: il battito dopo non deve ricominciare
            OnPropertyChanged(nameof(CurrentDay));
            OnPropertyChanged(nameof(IsSelectedDayToday));
            Period.FollowToday(before);
            if (node.NodeType == NodeType.Group)
            {
                SelectedDay = _shownToday;   // un gruppo sta sempre su oggi, come la sua Panoramica
                await ReloadGroupAsync().ConfigureAwait(true);
                return;
            }
            if (SelectedDay == before && !HasWritingInProgress) await SelectDayAsync(_shownToday).ConfigureAwait(true);
            if (Node?.Id != node.Id) return;
            await Task.WhenAll(TodayStrip.LoadAsync(node, _dayBoundary), Detail.LoadAsync(node, _dayBoundary),
                LoadFiguresAsync(CancellationToken.None), Calendar.JumpAsync(), ReloadHistoryAsync(CancellationToken.None)).ConfigureAwait(true);
        }
        catch (System.Exception ex) { FailureLog.Write("CheckDayRollover failed", ex); }
    }

    public async Task LoadAsync(Guid? habitNodeId, CancellationToken ct = default)
    {
        _dayWatch.Clear();   // si riparte dal giorno del nuovo caricamento
        // Un clic su un'altra abitudine non perde il testo del blocco del giorno: si salva sulla sua (contesto ancora vecchio).
        if (DayNote.CanSave) await DayNote.SaveCommand.ExecuteAsync(null).ConfigureAwait(true);
        var generation = ++_loadGeneration;

        if (habitNodeId is null)
        {
            Node = null;
            QuickAdd = null;
            Case = null;
            _isSessionCounter = false;
            SwapSessions(null);
            OnPropertyChanged(nameof(HasNode));
            OnPropertyChanged(nameof(Name));
            return;
        }

        var node = await _nodes.GetAsync(habitNodeId.Value, ct).ConfigureAwait(true);
        if (generation != _loadGeneration) return; // superseded by a newer load/deselect

        // Su un diario la colonna Note c'è solo se ha già note libere. Il conto si legge qui, PRIMA di cambiare soggetto:
        // Node notifica le colonne, e col conto del soggetto di prima la colonna si chiuderebbe per riaprirsi subito dopo.
        var isJournal = node?.HabitType == HabitType.Journal;
        var hasQuickNotes = isJournal
            && (await _noteService.ListByHabitAsync(node!.Id, ct).ConfigureAwait(true)).Any(n => n.Category == NoteCategory.Veloce);
        if (generation != _loadGeneration) return;
        _journalHasQuickNotes = hasQuickNotes;
        Notes.IsReadOnlyLegacy = isJournal;
        // Una colonna a tutta scheda che qui non esiste (Note su un diario, Cronologia su un gruppo) lascerebbe lo schermo vuoto.
        if (node is not null && FocusedColumn is { } focused && !IsColumnApplicable(focused, node)) FocusedColumn = null;
        if (node?.Id != Node?.Id) LeaveFullScreen();   // lo schermo intero era per quell'altro diario
        Node = node;
        NotifyShowFlags();   // ricaricando lo stesso soggetto Node non cambia: le colonne si notificano comunque
        OnPropertyChanged(nameof(HasNode));
        OnPropertyChanged(nameof(Name));
        if (node is null) { QuickAdd = null; return; }

        // Restore this subject's own open-column set (per-habit prefs → live carry-over → legacy global →
        // per-type default). Must run BEFORE the editorTask line below so a restored-open Configura loads.
        await RestoreColumnsForSubjectAsync(node, ct).ConfigureAwait(true);
        if (generation != _loadGeneration) return;

        // Un solo posto in tutta la schermata decide a che giorno appartengono le cose (spec R9 §3.3):
        // i pannelli lo ricevono, non lo ricalcolano. Va risolto PRIMA di qualunque pannello, ramo
        // gruppo compreso: caricare la Panoramica sopra questa riga le consegnava il confine del
        // soggetto PRECEDENTE (o DayBoundary.Utc al primo caricamento), cioe' lo stato di un soggetto
        // che sanguina su un altro — la classe di difetto che i generation-guard esistono per evitare.
        _dayBoundary = await _resetTimes.GetDayBoundaryAsync(node.Id, ct).ConfigureAwait(true);
        // Records lo gira ai suoi due figli (registrazioni e periodi); CompletionList e' l'altra
        // istanza, quella della Cronologia, e va servita a parte.
        Records.DayBoundary = _dayBoundary;
        CompletionList.DayBoundary = _dayBoundary;
        OnPropertyChanged(nameof(GroupSubtitle));
        if (generation != _loadGeneration) return;

        if (node.NodeType == NodeType.Group)
        {
            await Panoramica.LoadAsync(node, _dayBoundary, ct).ConfigureAwait(true);
            if (generation != _loadGeneration) return;
            await LoadGroupFiguresAsync(ct).ConfigureAwait(true);
        }

        // Journal Cronologia shows the paired diary note body + deletes the pair via IDiaryService.
        CompletionList.IsJournal = node.HabitType == HabitType.Journal;

        // Config is needed for QuickAdd, TimerControl and the records lists; fetch once, share. Awaited
        // before the parallel block because the lists must know the series names BEFORE they populate.
        var config = await _configs.GetAsync(node.Id, ct).ConfigureAwait(true);
        if (generation != _loadGeneration) return;
        ShareWithLists(config);
        var metricsList = node.NodeType == NodeType.Group
            ? (IReadOnlyList<MetricDefinition>)Array.Empty<MetricDefinition>()
            : await _metrics.ListByHabitAsync(node.Id, ct: ct).ConfigureAwait(true);
        if (generation != _loadGeneration) return;
        Case = node.NodeType == NodeType.Group ? null
            : HabitCases.Resolve(node.HabitType ?? HabitType.Action, config, metricsList.Count);
        _config = config;
        _isSessionCounter = node.NodeType != NodeType.Group
            && Recordum.Core.Composition.SessionCounterRules.IsSessionCounter(node.HabitType, config, metricsList);
        if (_isSessionCounter)
        {
            if (Sessions is null)
                SwapSessions(new Sessions.SessionListViewModel(_completions, _confirmationDialog, _clock, _events));
        }
        else
        {
            SwapSessions(null);
        }
        // Un gruppo (Ruling 4): il suo inizio l'ha già calcolato GroupFiguresViewModel, caricato sopra.
        _startDay = node.NodeType == NodeType.Group ? GroupFigures?.StartDay
            : _starts is not null ? await _starts.GetStartDayAsync(node.Id, ct).ConfigureAwait(true) : null;
        if (generation != _loadGeneration) return;
        var line = await ScheduleLineAsync(node, config, ct).ConfigureAwait(true);
        if (generation != _loadGeneration) return;
        // Il telefono apre la prima scheda quando arriva questa riga: si annuncia anche se è la stessa di prima, o vuota.
        if (line == ScheduleLabel) OnPropertyChanged(nameof(ScheduleLabel)); else ScheduleLabel = line;
        await LoadFiguresAsync(ct).ConfigureAwait(true);
        if (generation != _loadGeneration) return;

        var listTask = CompletionList.LoadAsync(node.Id, ct);
        var quickAddTask = BuildQuickAddAsync(node, ct);
        var notesTask = Notes.LoadAsync(node.Id, _dayBoundary, ct);
        var detailTask = Detail.LoadAsync(node, _dayBoundary, ct);
        var todayTask = TodayStrip.LoadAsync(node, _dayBoundary, ct);
        // Configura already open (restored or carried over from the previous subject): load its editor too.
        var editorTask = IsConfiguraOpen ? Editor.LoadAsync(node.Id, ct) : Task.CompletedTask;
        await Task.WhenAll(listTask, quickAddTask, notesTask, detailTask, todayTask, editorTask).ConfigureAwait(true);
        if (generation != _loadGeneration) return; // a deselect/newer selection won the race

        Calendar.CompletedColorHex = node.Color;
        Calendar.NoteColorHex = config?.NoteMarkerColor ?? "#e0b341";
        // A39: il mese aperto e il giorno preselezionato vengono dal confine, non dall'ora locale
        // nuda — o con reset 04:00 il calendario si apre sul giorno dopo rispetto a tutto il resto.
        var today = _dayBoundary.Today(_clock);
        // Il composer del diario puo' aprirsi su un altro giorno (bozza scritta ieri): il calendario mostra quello.
        var shown = JournalQuickEntry?.Day ?? today;
        await Calendar.LoadAsync(shown.Year, shown.Month, shown, _dayBoundary, ct).ConfigureAwait(true);
        if (generation != _loadGeneration) return;

        // Mirror the calendar's pre-selected day into QuickAdd so both controls agree before the first click.
        if (QuickAdd is not null && Calendar.SelectedDate is { } preSelected)
            QuickAdd.CompletionDate = preSelected.ToDateTime(TimeOnly.MinValue);

        DayNote.SetContext(node.Id, node.HabitType == HabitType.Journal);
        Records.SetContext(node.Id, node.HabitType == HabitType.Journal,
            isResistance: node.HabitType == HabitType.Resistance, seriesLabelsJson: config?.SeriesLabelsJson);
        PeriodRecords.DayBoundary = _dayBoundary;
        PeriodRecords.SetContext(node.Id, node.HabitType == HabitType.Journal,
            isResistance: node.HabitType == HabitType.Resistance, seriesLabelsJson: config?.SeriesLabelsJson);
        SelectedDay = Calendar.SelectedDate ?? today;
        _shownToday = today;
        _dayWatch.Register(CheckDayRollover);
        // Il periodo di partenza: Anno per un gruppo (la mappa dell'anno), Mese per un'abitudine; passando da un tipo
        // all'altro riparte dal suo; fra soggetti dello stesso tipo resta la scelta dell'utente.
        var isGroup = node.NodeType == NodeType.Group;
        Period.SetContext(_dayBoundary, _startDay ?? _dayBoundary.DayOf(node.CreatedAt),
            isGroup == _periodForGroup ? null : isGroup ? History.HistoryPeriod.Year : History.HistoryPeriod.Month);
        _periodForGroup = isGroup;
        await ReloadHistoryAsync(ct).ConfigureAwait(true);
        if (generation != _loadGeneration) return;
        if (QuickAdd is not null) await QuickAdd.LoadDayAsync(ct).ConfigureAwait(true);
        await RefreshUndoAsync(ct).ConfigureAwait(true);
        if (Calendar.SelectedDate is { } sel)
        {
            Notes.SetCalendarDay(sel);
            JournalQuickEntry?.SetDay(sel);
            await DayNote.LoadDayAsync(sel, ct).ConfigureAwait(true);
            await PushDaySummaryAsync(sel, ct).ConfigureAwait(true);
            await Records.ShowDayAsync(sel, ct).ConfigureAwait(true);
            if (Sessions is not null)
                await Sessions.LoadAsync(node.Id, _dayBoundary, sel, ct).ConfigureAwait(true);
        }
        else if (Sessions is not null)
        {
            await Sessions.LoadAsync(node.Id, _dayBoundary, today, ct).ConfigureAwait(true);
        }

        await TimerControl.SetContextAsync(node, config, ct).ConfigureAwait(true);
    }

    // Cio' che il quick-add mostra della config e delle metriche: se cambia, la forma e' vecchia e si ricostruisce;
    // se non cambia (l'abitudine rinominata o ricolorata, scritture non correlate) i valori digitati restano.
    private string _quickAddShape = "";

    // GIO-23: la scala fa parte della forma (estremi, precisione, scaglioni): una scala modificata in Configura ricostruisce il
    // quick-add. Anche le parole accanto alle caselle: il nome del campo e quello della sua unita' (W2V-11).
    private async Task<string> QuickAddShapeAsync(HabitConfig? cfg, IReadOnlyList<MetricDefinition> defs, CancellationToken ct)
    {
        var scales = await _refData.ListScalesAsync(ct).ConfigureAwait(true);
        var units = await _refData.ListUnitsAsync(ct).ConfigureAwait(true);
        return $"{cfg?.Repeatable == true}|" + string.Join(";", defs.OrderBy(m => m.SortOrder).Select(m =>
            $"{m.Id}/{m.Name}/{m.Type}/{m.ScaleTemplateId}/{m.UnitOfMeasureId}"
            + (units.FirstOrDefault(u => u.Id == m.UnitOfMeasureId) is { } unit ? $"={Templates.UnitLabel.For(unit)}" : "")
            + (scales.FirstOrDefault(sc => sc.Id == m.ScaleTemplateId) is { } sc
                ? $"/{sc.MinValue}:{sc.MaxValue}:{sc.Precision}:" + string.Join(",", sc.Anchors.OrderBy(a => a.Value).Select(a => $"{a.Value}={a.Label}"))
                : "")));
    }

    private async Task BuildQuickAddAsync(HabitNode node, CancellationToken ct)
    {
        _quickAddShape = await QuickAddShapeAsync(await _configs.GetAsync(node.Id, ct).ConfigureAwait(true),
            await _metrics.ListByHabitAsync(node.Id, ct: ct).ConfigureAwait(true), ct).ConfigureAwait(true);
        _isQuickNoteJournal = false;
        JournalQuickEntry = null;
        if (node.HabitType == HabitType.Journal)
        {
            var prefs = await _uiPrefs.GetAsync(node.Id, ct).ConfigureAwait(true);
            await LoadDiaryPageAsync(prefs.JournalGesture != JournalPrimaryGesture.QuickNote, ct).ConfigureAwait(true);
            // Senza l'editor Markdown (Avalonia fino a F2d-2, WPF senza WebView2) ogni diario apre la nota veloce.
            _isQuickNoteJournal = prefs.JournalGesture == JournalPrimaryGesture.QuickNote || !Availability.IsAvailable;
            if (_isQuickNoteJournal)
            {
                var composer = new JournalQuickEntryViewModel(
                    _diary, _noteService, _attachments, _photoImporter, _tags, _openFileDialog, _confirmationDialog, _clock, _appSettings, _camera);
                await composer.LoadAsync(node, _dayBoundary, prefs.JournalGesture != JournalPrimaryGesture.QuickNote, ct).ConfigureAwait(true);
                // A schermo intero la voce salvata sparirebbe e basta: nella finestra si legge sotto l'editor.
                composer.EntrySaved += (_, _) => LeaveFullScreen();
                composer.EditStarted += (_, _) => RequestWriting();
                JournalQuickEntry = composer;
                QuickAdd = null;          // niente editor Markdown per questa abitudine
                NotifyQuickAddRouting();
                return;
            }
        }

        QuickAddViewModelBase? vm = node.HabitType switch
        {
            HabitType.Action => new ActionQuickAddViewModel(_completions, _clock),
            HabitType.Counter => await BuildCounterQuickAddAsync(ct).ConfigureAwait(true),
            HabitType.Resistance => new AbstinenceQuickAddViewModel(_completions, _abstinence, _clock, _ticks, _noteService),
            HabitType.Journal => new JournalQuickAddViewModel(_completions, _clock, _diary),
            HabitType.State => new MeasuredQuickAddViewModel(_completions, _metrics, _refData, _clock, _timers, _ticks, _events),
            _ => null,
        };
        if (vm is null) { QuickAdd = null; return; }
        vm.Node = node;
        // Il confine prima di ogni Load: il quick-add ci decide la data iniziale e se una
        // registrazione e' retroattiva, e CompletionDate e' stata costruita col default.
        vm.DayBoundary = _dayBoundary;
        vm.CompletionDate = _dayBoundary.Today(_clock).ToDateTime(TimeOnly.MinValue);
        switch (vm)
        {
            case AbstinenceQuickAddViewModel ab: await ab.LoadAsync(_dayBoundary, ct).ConfigureAwait(true); break;
            case MeasuredQuickAddViewModel mq: await mq.LoadMetricsAsync(ct).ConfigureAwait(true); break;
            case CounterSeriesQuickAddViewModel cs: await cs.LoadMetricsAsync(ct).ConfigureAwait(true); break;
            case CounterTapQuickAddViewModel tap: await tap.LoadDayAsync(ct).ConfigureAwait(true); break;
        }
        QuickAdd = vm;

        // Counter splits by shape: bare (no metrics) records single-tap occurrences; with
        // metrics it records valid series rows (spec multivalue §4.1).
        async Task<QuickAddViewModelBase> BuildCounterQuickAddAsync(CancellationToken c)
        {
            var defs = await _metrics.ListByHabitAsync(node.Id, ct: c).ConfigureAwait(true);
            if (defs.Count == 0)
                return new CounterTapQuickAddViewModel(_completions, _clock);
            var cfg = await _configs.GetAsync(node.Id, c).ConfigureAwait(true);
            var vm = new CounterSeriesQuickAddViewModel(_completions, _metrics, _refData, _clock, _timers, _configs, _ticks, _events);
            vm.SetRegistrationConfig(cfg?.Repeatable ?? false, cfg?.SeriesLabelsJson);
            return vm;
        }
    }

    private async void OnCompletionEvent(EventEnvelope envelope)
    {
        // async void bus handler: swallow + trace transient failures so an event reaction can never
        // surface as an unobserved exception → DispatcherUnhandledException → crash (CR15).
        try
        {
            if (Node is null) return;
            var habitId = envelope.Payload switch
            {
                CompletionRecordedPayload r => r.HabitNodeId,
                CompletionUpdatedPayload u => u.HabitNodeId,
                CompletionDeletedPayload d => d.HabitNodeId,
                _ => Guid.Empty,
            };
            // Una registrazione di una figlia sposta i numeri del gruppo che si sta guardando.
            if (IsGroupNode) { await ReloadGroupIfDescendantAsync(habitId).ConfigureAwait(true); return; }
            if (habitId == Node.Id) await ReloadRecordsAsync(Node).ConfigureAwait(true);
        }
        catch (System.Exception ex) { FailureLog.Write("OnCompletionEvent failed", ex); }
    }

    /// <summary>Rilegge tutto ciò che legge le registrazioni dell'abitudine, senza toccare il giorno scelto.</summary>
    private Task ReloadRecordsAsync(HabitNode node)
    {
        var reloads = new List<Task>
        {
            CompletionList.LoadAsync(node.Id),
            Records.ReloadAsync(),
            TodayStrip.LoadAsync(node, _dayBoundary),
            Calendar.JumpAsync(),
            ReloadHistoryAsync(CancellationToken.None),
        };
        // The tap quick-add counts the day in a local field it bumps per tap, so a completion
        // deleted from the records list would leave it reading high (W23-VF1). Re-read from the DB.
        if (QuickAdd is not null) reloads.Add(QuickAdd.LoadDayAsync());
        reloads.Add(RefreshUndoAsync(CancellationToken.None));
        reloads.Add(LoadFiguresAsync(CancellationToken.None));
        // Una voce cancellata dalla Cronologia non deve restare nella colonna Diario (M4).
        if (JournalQuickEntry is { } journal && IsJournal) reloads.Add(journal.RefreshEntriesAsync());
        return Task.WhenAll(reloads);
    }

    /// <summary>Rilegge tutto ciò che legge lo stato dell'astinenza: il riepilogo del Dettaglio, i segni del
    /// calendario, gli elenchi della Cronologia (un periodo chiuso smette di dire "In corso"), la striscia, le
    /// cifre e la casella (eliminato il periodo aperto torna "Non iniziata" invece di un orologio che corre).</summary>
    private async Task ReloadAbstinenceAsync(HabitNode node)
    {
        var reloads = new List<Task>
        {
            Detail.LoadAsync(node, _dayBoundary),
            Calendar.JumpAsync(),
            ReloadHistoryAsync(CancellationToken.None),
            Records.ReloadAsync(),
            TodayStrip.LoadAsync(node, _dayBoundary),
            LoadFiguresAsync(CancellationToken.None),
            RefreshScheduleLineAsync(node),
        };
        if (QuickAdd is AbstinenceQuickAddViewModel ab) reloads.Add(ab.LoadAsync(_dayBoundary));
        await Task.WhenAll(reloads).ConfigureAwait(true);
        NotifyDayWords();
    }

    private async void OnAbstinenceEvent(EventEnvelope envelope)
    {
        try
        {
            if (envelope.Payload is not AbstinenceChangedPayload a || Node is not { } node) return;
            if (IsGroupNode) await ReloadGroupIfDescendantAsync(a.HabitNodeId).ConfigureAwait(true);
            else if (a.HabitNodeId == node.Id) await ReloadAbstinenceAsync(node).ConfigureAwait(true);
        }
        catch (System.Exception ex) { FailureLog.Write("OnAbstinenceEvent failed", ex); }
    }

    // L'inizio della giornata dell'app (Impostazioni › Generale) sposta il confine del giorno di tutta la schermata: si
    // rifà il caricamento, come per l'inizio della giornata della singola abitudine. Un testo in corso resta sul suo giorno.
    private async void OnDayStartChanged(EventEnvelope envelope)
    {
        try
        {
            if (Node is { } node && !HasWritingInProgress) await LoadAsync(node.Id).ConfigureAwait(true);
        }
        catch (System.Exception ex) { FailureLog.Write("OnDayStartChanged failed", ex); }
    }

    // Un'unione, di solito in sottofondo, può aver cambiato tutto ciò che si guarda, o averlo tolto. Si rilegge come dopo un
    // gesto fatto altrove: il giorno scelto e ciò che si sta scrivendo restano. La colonna Note si rilegge da sé.
    private async void OnDataMerged(EventEnvelope envelope)
    {
        try
        {
            if (Node is not { } node) return;
            var exists = await _nodes.GetAsync(node.Id).ConfigureAwait(true) is not null;
            var day = await _resetTimes.GetDayBoundaryAsync(node.Id).ConfigureAwait(true);
            if (Node?.Id != node.Id) return;
            if (!exists) { SubjectGone?.Invoke(this, EventArgs.Empty); return; }
            // Può arrivare anche un altro inizio della giornata (dell'app, di un gruppo): vale ciò che vale per OnDayStartChanged.
            if (day != _dayBoundary && !HasWritingInProgress) { await LoadAsync(node.Id).ConfigureAwait(true); return; }
            await RefreshSubjectAsync(node).ConfigureAwait(true);
            if (Node is not { NodeType: NodeType.Habit } habit || habit.Id != node.Id) return;
            await ReloadRecordsAsync(habit).ConfigureAwait(true);
            if (habit.HabitType == HabitType.Resistance) await ReloadAbstinenceAsync(habit).ConfigureAwait(true);
            if (DayNote.HasDate && !DayNote.CanSave) await DayNote.LoadDayAsync(SelectedDay).ConfigureAwait(true);
        }
        catch (System.Exception ex) { FailureLog.Write("OnDataMerged failed", ex); }
    }

    /// <summary>L'abitudine (o il gruppo) che la schermata mostra è finita nel cestino.</summary>
    public event EventHandler? SubjectGone;

    private bool _treeReloadPending;

    // Qualcuno è nato, si è spostato o è finito nel cestino. Se è chi si guarda: sparito, la schermata non ha più senso;
    // spostato, può essere cambiato l'inizio della sua giornata (lo eredita dal gruppo). Un gruppo rilegge le sue figlie: chi
    // esce non è più fra quelle di adesso e chi entra non c'è ancora, quindi si rilegge sempre, una volta per ondata.
    private async void OnTreeChanged(EventEnvelope envelope)
    {
        try
        {
            if (Node is not { } node) return;
            var (id, gone) = envelope.Payload switch
            {
                HabitDeletedPayload d => (d.HabitNodeId, true),
                HabitMovedPayload m => (m.HabitNodeId, false),
                HabitCreatedPayload c => (c.HabitNodeId, false),
                _ => (Guid.Empty, false),
            };
            if (id == node.Id)
            {
                if (gone) SubjectGone?.Invoke(this, EventArgs.Empty);
                else if (!HasWritingInProgress) await LoadAsync(node.Id).ConfigureAwait(true);
                return;
            }
            if (!IsGroupNode || _treeReloadPending) return;
            _treeReloadPending = true;
            await Task.Yield();   // gli altri annunci della stessa ondata sono già in coda
            _treeReloadPending = false;
            await ReloadGroupAsync().ConfigureAwait(true);
        }
        catch (System.Exception ex) { FailureLog.Write("OnTreeChanged failed", ex); }
    }

    /// <summary>Solo un evento di un'abitudine (o sottogruppo) del gruppo lo rilegge: su un gruppo grande costa.</summary>
    private Task ReloadGroupIfDescendantAsync(Guid habitId)
        => Panoramica.Contains(habitId) ? ReloadGroupAsync() : Task.CompletedTask;

    private async void OnNoteEvent(EventEnvelope envelope)
    {
        try
        {
            if (Node is null) return;
            var habitId = envelope.Payload switch
            {
                NoteCreatedPayload c => c.HabitNodeId,
                NoteUpdatedPayload u => u.HabitNodeId,
                NoteDeletedPayload d => d.HabitNodeId,
                _ => Guid.Empty,
            };
            if (habitId != Node.Id) return;
            // Una voce del diario modificata pubblica solo NoteUpdated: la Cronologia si rilegge qui (I1).
            // La nota del giorno è la stessa della colonna Note: si rilegge, ma mai sopra un testo non salvato.
            if (DayNote.HasDate && !DayNote.CanSave) await DayNote.LoadDayAsync(SelectedDay).ConfigureAwait(true);
            if (CompletionList.IsJournal) await Task.WhenAll(Calendar.JumpAsync(), CompletionList.LoadAsync(Node.Id), ReloadHistoryAsync(CancellationToken.None)).ConfigureAwait(true);
            else await Task.WhenAll(Calendar.JumpAsync(), ReloadHistoryAsync(CancellationToken.None)).ConfigureAwait(true);
        }
        catch (System.Exception ex) { FailureLog.Write("OnNoteEvent failed", ex); }
    }

    // A habit edit in Configura (name/color/icon) must reflect live in the open workspace:
    // refresh the cached node and recolor the calendar markers.
    private async void OnHabitUpdatedEvent(EventEnvelope envelope)
    {
        try
        {
            if (Node is null || envelope.Payload is not HabitUpdatedPayload p) return;
            // Una figlia rinominata o ricolorata: la colonna e "Insieme" del gruppo aperto la mostrano.
            if (p.HabitNodeId != Node.Id)
            {
                if (IsGroupNode) await ReloadGroupIfDescendantAsync(p.HabitNodeId).ConfigureAwait(true);
                return;
            }
            await RefreshSubjectAsync(Node).ConfigureAwait(true);
        }
        catch (System.Exception ex) { FailureLog.Write("OnHabitUpdatedEvent failed", ex); }
    }

    /// <summary>L'abitudine (o il gruppo) e la sua configurazione, rilette sul posto: il giorno scelto e i valori digitati restano.</summary>
    private async Task RefreshSubjectAsync(HabitNode node)
    {
        var refreshed = await _nodes.GetAsync(node.Id).ConfigureAwait(true);
        if (refreshed is null || Node is null || refreshed.Id != Node.Id) return;
        // reset_time non e' versionato (CLAUDE.md §5): cambiarlo sposta il confine del giorno di tutta la
        // schermata (calendario "oggi", Cronologia, fascia Oggi). Il confine si risolve in LoadAsync, una volta:
        // qui si rifa' il caricamento invece di ritoccare un pannello alla volta.
        if (refreshed.ResetTime != Node.ResetTime)
        {
            await LoadAsync(refreshed.Id).ConfigureAwait(true);
            return;
        }
        Node = refreshed;
        OnPropertyChanged(nameof(Name));
        Calendar.CompletedColorHex = refreshed.Color;

        // A config write (HabitConfigService publishes HabitUpdated) can re-shape the open screen: a "repeatable"
        // flip rebuilds the registration module, a timer change re-reads the Cronologia stopwatch. Both only when
        // the value actually changed, so a rename/recolor never wipes half-typed values.
        var cfg = await _configs.GetAsync(refreshed.Id).ConfigureAwait(true);
        var defs = await _metrics.ListByHabitAsync(refreshed.Id).ConfigureAwait(true);
        var segs = cfg?.TimerMode == TimerMode.Session ? await _configs.ListSegmentsAsync(refreshed.Id).ConfigureAwait(true) : [];
        if (Node is null || Node.Id != refreshed.Id) return;
        if (refreshed.NodeType != NodeType.Group)
            Case = HabitCases.Resolve(refreshed.HabitType ?? HabitType.Action, cfg, defs.Count);
        _config = cfg;
        _isSessionCounter = refreshed.NodeType != NodeType.Group
            && Recordum.Core.Composition.SessionCounterRules.IsSessionCounter(refreshed.HabitType, cfg, defs);
        // Dopo la configurazione, che decide tinte e parole dei giorni. Un gruppo: l'obiettivo (GoalService pubblica HabitUpdated
        // del gruppo) sta nella Panoramica e nei numeri della testa.
        await Task.WhenAll(Calendar.JumpAsync(),
            IsGroupNode ? ReloadGroupAsync() : ReloadHistoryAsync(CancellationToken.None)).ConfigureAwait(true);
        if (Node is null || Node.Id != refreshed.Id) return;
        if (_isSessionCounter)
        {
            if (Sessions is null)
                SwapSessions(new Sessions.SessionListViewModel(_completions, _confirmationDialog, _clock, _events));
            await Sessions!.LoadAsync(refreshed.Id, _dayBoundary, SelectedDay).ConfigureAwait(true);
        }
        else
        {
            SwapSessions(null);
        }
        await RefreshScheduleLineAsync(refreshed).ConfigureAwait(true);
        await LoadFiguresAsync(CancellationToken.None).ConfigureAwait(true);
        if (QuickAdd is not null && await QuickAddShapeAsync(cfg, defs, CancellationToken.None).ConfigureAwait(true) != _quickAddShape)
        {
            await BuildQuickAddAsync(refreshed, CancellationToken.None).ConfigureAwait(true);
            // Il comando ricostruito nasce su oggi: torna sul giorno scelto, o registrerebbe nel giorno sbagliato.
            if (QuickAdd is { } rebuilt)
            {
                rebuilt.CompletionDate = SelectedDay.ToDateTime(TimeOnly.MinValue);
                await rebuilt.LoadDayAsync().ConfigureAwait(true);
            }
        }
        var segmentsChanged = !segs.Select(x => (x.Id, x.Name, x.IsRest)).SequenceEqual(TimerControl.Segments.Select(x => (x.Id, x.Name, x.IsRest)));
        if (segmentsChanged || cfg?.TimerMode != TimerControl.Mode || (cfg?.HasIntegratedTimer == true && cfg.TimerMode is not null) != TimerControl.IsApplicable)
            await TimerControl.SetContextAsync(refreshed, cfg).ConfigureAwait(true);

        // Obiettivo, unita', etichette di scala, ritmo e streak vivono nella fascia Oggi e nelle liste della
        // Cronologia: si rileggono, senza toccare il giorno scelto ne' i valori digitati nel quick-add.
        ShareWithLists(cfg);
        await Task.WhenAll(TodayStrip.LoadAsync(refreshed, _dayBoundary), Detail.LoadAsync(refreshed, _dayBoundary),
            CompletionList.LoadAsync(refreshed.Id), Records.ReloadAsync(), PeriodRecords.ShowRangeAsync(Period.From, Period.To)).ConfigureAwait(true);
    }

    /// <summary>Ciò che le righe prendono dalla configurazione, uguale per tutti gli elenchi (UX2A-8: quello dimenticato restava vecchio
    /// fino al prossimo evento). Va dato prima di caricarli.</summary>
    private void ShareWithLists(HabitConfig? config)
    {
        foreach (var list in new[] { CompletionList, Records.Records, PeriodRecords.Records })
        {
            list.SeriesLabelsJson = config?.SeriesLabelsJson;
            list.LateHelp = StreakLabels.LateHelp(config);
        }
    }

    private async Task<CalendarMarkers> LoadMarkersAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var node = Node;
        if (node is null) return new CalendarMarkers([]);

        if (node.HabitType == HabitType.Resistance)
            return await BuildAbstinenceMarkersAsync(node, from, to, ct).ConfigureAwait(true);

        var magByDate = new Dictionary<DateOnly, decimal>();
        var secByDate = new Dictionary<DateOnly, long>();
        var noteByDate = new Dictionary<DateOnly, int>();

        var last = new DateOnly(to.Year, to.Month, 1);

        // Fire every month's two queries concurrently (each opens its own SQLite connection; readers
        // don't block readers) instead of 2×N sequential awaits, so re-running this on each
        // completion/note stays inside the home perf budget (CR24).
        var monthTasks = new List<(Task<IReadOnlyList<Recordum.Core.Abstractions.Services.Dtos.DailyMagnitude>> Mags,
                                   Task<IReadOnlyList<Recordum.Core.Abstractions.Services.Dtos.DayNoteCount>> Notes)>();
        for (var cursor = new DateOnly(from.Year, from.Month, 1); cursor <= last; cursor = cursor.AddMonths(1))
        {
            monthTasks.Add((
                _completions.GetDailyMagnitudeAsync(node.Id, cursor.Year, cursor.Month, ct).AsTask(),
                _noteService.ListNoteCountsInMonthAsync(node.Id, cursor.Year, cursor.Month, ct).AsTask()));
        }
        await Task.WhenAll(monthTasks.SelectMany(t => new Task[] { t.Mags, t.Notes })).ConfigureAwait(true);
        foreach (var (magsTask, notesTask) in monthTasks)
        {
            foreach (var m in magsTask.Result)
            {
                magByDate[m.Date] = m.Magnitude;
                secByDate[m.Date] = m.Seconds;
            }
            foreach (var n in notesTask.Result) noteByDate[n.Date] = n.Count;
        }

        var rangeMax = magByDate.Count > 0 ? magByDate.Values.Max() : 0m;
        var rangeMaxSec = secByDate.Count > 0 ? secByDate.Values.Max() : 0L;
        var type = node.HabitType ?? HabitType.Action;
        // A State's intensity is where the value sits on its scale, not how it compares to the month's best.
        var stateScale = type == HabitType.State ? (await ResolvePrimaryDisplayAsync(node, ct).ConfigureAwait(true)).scale : null;
        var words = await DayWordsAsync(node, from, to, ct).ConfigureAwait(true);

        var days = new List<CalendarDayMarker>();
        foreach (var date in magByDate.Keys.Union(noteByDate.Keys).Distinct())
        {
            // Presence in magByDate = a real completion that day. Kept distinct from the magnitude
            // value so a State day on a 0-based scale (mag == 0) still renders as recorded (CR5),
            // while a date that only carries a note (no completion) stays untinted.
            var hasCompletion = magByDate.TryGetValue(date, out var mv);
            var mag = hasCompletion ? mv : 0m;
            var secs = hasCompletion && secByDate.TryGetValue(date, out var sv) ? sv : 0L;
            var noteCount = noteByDate.TryGetValue(date, out var nc) ? nc : 0;
            var tint = _isSessionCounter
                ? TintStepFor(type, secs, rangeMaxSec, hasCompletion)
                : TintStepFor(type, mag, rangeMax, hasCompletion, stateScale);
            days.Add(new CalendarDayMarker(date, tint, NumberFor(type, mag, hasCompletion), noteCount, Words: hasCompletion ? words(date, mag) : null));
        }
        return new CalendarMarkers(days);
    }

    /// <summary>Che cosa dire di un giorno registrato: quello che ne direbbe un grafico della stessa abitudine («12 L», «1 h 30 min»,
    /// «Bene»). Quante registrazioni sono si dice solo quando non c'è altro.</summary>
    private async Task<Func<DateOnly, decimal, string?>> DayWordsAsync(HabitNode node, DateOnly from, DateOnly to, CancellationToken ct)
    {
        string Times(decimal n) => _isSessionCounter
            ? AmountText.Count(n, Resources.Strings.Sessions_Count_One, Resources.Strings.Sessions_Count_Many)
            : AmountText.Count(n, Resources.Strings.Count_Times_One, Resources.Strings.Count_Times_Many);
        var type = node.HabitType ?? HabitType.Action;
        if (type is not (HabitType.Counter or HabitType.State)) return (_, n) => n > 1 ? Times(n) : null;

        var measure = Presentation.Charts.ChartMeasures.Of(type, _config,
            await _metrics.ListByHabitAsync(node.Id, ct: ct).ConfigureAwait(true),
            await _refData.ListUnitsAsync(ct).ConfigureAwait(true),
            await _refData.ListScalesAsync(ct).ConfigureAwait(true))[0];
        if (measure.What == SeriesWhat.Days) return (_, _) => null;
        if (measure.What == SeriesWhat.Times) return (_, n) => Times(n);
        var values = (await _series.GetAsync(node.Id, measure.What, measure.FieldId, from, to, ct).ConfigureAwait(true))
            .ToDictionary(d => d.Day, d => SeriesBuckets.ValueOf(d, measure.Rule));
        return (day, n) => values.TryGetValue(day, out var value) ? measure.Write(value) : Times(n);
    }

    /// <summary>Calendar marker builder for <see cref="HabitType.Resistance"/> habits. Derives day colors
    /// from <see cref="IAbstinenceService.ListPeriodsAsync"/> instead of the completion heatmap (which is
    /// always empty for Resistance in the new explicit-state model).</summary>
    /// <remarks>
    /// Classification per day in [from, to]:
    /// <list type="bullet">
    ///   <item>clean day (inside a period, not the closed end-day) → habit color + TintStep 3</item>
    ///   <item>lapse day (== a closed period's end-day) → danger hex + TintStep 4</item>
    ///   <item>gap day (after first period's start, not in any period, not future) → danger hex + TintStep 1</item>
    ///   <item>before first period / future → no marker</item>
    /// </list>
    /// Pauses are NOT reflected in calendar tinting (the streak engine still freezes streaks during pauses;
    /// only this coloring ignores them). Tracked as a known minor for a future improvement.
    /// </remarks>
    private async Task<CalendarMarkers> BuildAbstinenceMarkersAsync(
        HabitNode node, DateOnly from, DateOnly to, CancellationToken ct)
    {
        // Periodo a durata zero (riparazione dell'unione): resta nell'elenco ma non segna ricadute o buchi.
        var periods = (await _abstinence.ListPeriodsAsync(node.Id, from, to, ct).ConfigureAwait(true))
            .Where(p => p.EndedAtMs != p.StartedAtMs)
            .ToList();
        // R10: era QUI che la colorazione del calendario diceva un giorno e la griglia un altro —
        // i marker in UTC, il navigatore in locale. Ora la sorgente e' una sola.
        var today = _dayBoundary.Today(_clock);
        LastAbstinenceMarkersToday = today;

        // Notes still belong on Resistance days (diary/quick notes) even though the coloring is now
        // period-based, so gather note counts for the visible range and merge them into the markers.
        var noteByDate = new Dictionary<DateOnly, int>();
        var noteMonthTasks = new List<Task<IReadOnlyList<Recordum.Core.Abstractions.Services.Dtos.DayNoteCount>>>();
        var lastMonth = new DateOnly(to.Year, to.Month, 1);
        for (var cursor = new DateOnly(from.Year, from.Month, 1); cursor <= lastMonth; cursor = cursor.AddMonths(1))
            noteMonthTasks.Add(_noteService.ListNoteCountsInMonthAsync(node.Id, cursor.Year, cursor.Month, ct).AsTask());
        await Task.WhenAll(noteMonthTasks).ConfigureAwait(true);
        foreach (var t in noteMonthTasks)
            foreach (var n in t.Result) noteByDate[n.Date] = n.Count;

        if (periods.Count == 0)
        {
            // No abstinence periods yet, but note-only days must still render their badges.
            var noteOnly = noteByDate
                .Where(kv => kv.Value > 0)
                .Select(kv => new CalendarDayMarker(kv.Key, TintStep: 0, Number: null, NoteCount: kv.Value))
                .ToList();
            return new CalendarMarkers(noteOnly);
        }

        // Convert raw timestamps to date-range tuples.
        var dayPeriods = periods
            .Select(p => (
                StartDay: _dayBoundary.DayOf(p.StartedAtMs),
                EndDay: p.EndedAtMs.HasValue
                    ? _dayBoundary.DayOf(p.EndedAtMs.Value)
                    : today,
                IsClosed: p.EndedAtMs.HasValue))
            .ToList();

        var firstStart = dayPeriods.Min(p => p.StartDay);

        var days = new List<CalendarDayMarker>();
        foreach (var noteDate in noteByDate.Keys)
            if ((noteDate < from || noteDate > to) && noteByDate[noteDate] > 0)
                days.Add(new CalendarDayMarker(noteDate, TintStep: 0, Number: null, NoteCount: noteByDate[noteDate]));

        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var noteCount = noteByDate.TryGetValue(day, out var nc) ? nc : 0;

            if (day > today)
            {
                // Future days carry no period coloring, but a note badge may still exist.
                if (noteCount > 0)
                    days.Add(new CalendarDayMarker(day, TintStep: 0, Number: null, NoteCount: noteCount));
                continue;
            }

            // Find the first period that contains this day.
            bool found = false;
            (DateOnly StartDay, DateOnly EndDay, bool IsClosed) hit = default;
            foreach (var p in dayPeriods)
            {
                if (p.StartDay <= day && day <= p.EndDay) { hit = p; found = true; break; }
            }

            if (found)
            {
                if (hit.IsClosed && day == hit.EndDay)
                    // Lapse day: end of a closed period → danger color, full intensity.
                    days.Add(new CalendarDayMarker(day, TintStep: 4, Number: null, NoteCount: noteCount, Tint: MarkerTint.Danger));
                else
                    // Clean day: inside a period (not the lapse end) → habit color (default tint).
                    days.Add(new CalendarDayMarker(day, TintStep: 3, Number: null, NoteCount: noteCount, Words: Resources.Strings.History_Day_Free));
            }
            else if (day > firstStart)
            {
                // Gap day: after the first period started, not covered by any period → faint danger tint.
                days.Add(new CalendarDayMarker(day, TintStep: 1, Number: null, NoteCount: noteCount, Tint: MarkerTint.Danger));
            }
            else if (noteCount > 0)
            {
                // Before the first period's start: no coloring, but a note badge still shows.
                days.Add(new CalendarDayMarker(day, TintStep: 0, Number: null, NoteCount: noteCount));
            }
            // else: before the first period's start with no note → no marker (cell stays blank).
        }

        return new CalendarMarkers(days);
    }

    private static int TintStepFor(HabitType type, decimal mag, decimal monthMax, bool hasCompletion, ScaleTemplate? stateScale = null)
    {
        if (!hasCompletion) return 0; // only a note that day, no completion → no tint
        return DayIntensity.Step(type, mag, monthMax, stateScale is null ? null : (decimal)ScaleText.Fraction(stateScale, mag));
    }

    private static string? NumberFor(HabitType type, decimal mag, bool hasCompletion)
    {
        if (!hasCompletion) return null;
        return type switch
        {
            // State shows its recorded value, including 0 (the cell IS the scale level).
            HabitType.State => FormatMag(mag),
            HabitType.Counter => mag > 0 ? FormatMag(mag) : null,
            HabitType.Resistance => mag > 1 ? FormatMag(mag) : null,
            _ => mag > 1 ? $"{FormatMag(mag)}×" : null, // Action/Journal: hidden unless multiple
        };
    }

    /// <summary>Compact magnitude for a calendar cell: exact below 1000, then abbreviated (1.2k / 13k /
    /// 125k / 1.2M / 12M) so it fits the count ring. The exact value stays in the cell tooltip.</summary>
    private static string FormatMag(decimal mag)
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        if (mag >= 1000m)
            return AbbreviateLarge(mag, culture);
        return mag == Math.Truncate(mag)
            ? ((long)mag).ToString(culture)
            : mag.ToString("0.#", culture);
    }

    private static string AbbreviateLarge(decimal value, System.Globalization.CultureInfo culture)
    {
        var (scaled, suffix) = value < 1_000_000m ? (value / 1000m, "k") : (value / 1_000_000m, "M");
        // One decimal below 10 of the scaled unit (1.2k), whole numbers above (13k, 125k); trim a trailing .0.
        var rounded = scaled < 10m ? Math.Round(scaled, 1) : Math.Round(scaled, 0);
        var text = rounded == Math.Truncate(rounded)
            ? ((long)rounded).ToString(culture)
            : rounded.ToString("0.0", culture);
        return text + suffix;
    }

    private async void OnCalendarDateSelected(object? sender, DateOnly date)
    {
        try { await SelectDayAsync(date).ConfigureAwait(true); }
        catch (System.Exception ex) { FailureLog.Write("OnCalendarDateSelected failed", ex); }
    }

    /// <summary>Sceglie il giorno su cui registrare e che mostrano il giorno della Cronologia, la nota del giorno e le
    /// registrazioni. Lo chiamano il calendario di WPF, la mappa e "per un altro giorno"; il calendario resta allineato
    /// senza rialzare il suo evento.</summary>
    public async Task SelectDayAsync(DateOnly date)
    {
        // Una modifica aperta nel diario con cambiamenti chiede prima di sparire col giorno (Ruling 6): "No" lascia
        // tutto sul giorno di prima, calendario compreso.
        if (JournalQuickEntry is { } journal && date != journal.Day
            && !await journal.ConfirmDayChangeAsync().ConfigureAwait(true))
        {
            Calendar.RestoreSelection(journal.Day);
            return;
        }
        // Il testo scritto nella nota del giorno non si perde cambiando giorno.
        if (DayNote.CanSave) await DayNote.SaveCommand.ExecuteAsync(null).ConfigureAwait(true);
        SelectedDay = date;
        Map.SetSelected(date);
        if (Calendar.SelectedDate != date) Calendar.RestoreSelection(date);
        if (QuickAdd is not null)
            QuickAdd.CompletionDate = date.ToDateTime(TimeOnly.MinValue);
        // The tap quick-add's count belongs to the day it was loaded for: without this it kept
        // showing the previous day's total, and the next tap incremented from there (W23-VF1).
        if (QuickAdd is not null) await QuickAdd.LoadDayAsync().ConfigureAwait(true);
        Notes.SetCalendarDay(date);
        JournalQuickEntry?.SetDay(date);
        await DayNote.LoadDayAsync(date).ConfigureAwait(true);
        await PushDaySummaryAsync(date, CancellationToken.None).ConfigureAwait(true);
        if (Node is not null) await Records.ShowDayAsync(date).ConfigureAwait(true);
        if (Node is not null && Sessions is not null) await Sessions.LoadAsync(Node.Id, _dayBoundary, date).ConfigureAwait(true);
        // B1: l'elenco del periodo restituisce il giorno di prima e cede quello nuovo.
        if (Node is { NodeType: NodeType.Habit })
        {
            // SelectedDay, non date: dopo le attese qui sopra un clic più recente può aver già scelto un altro giorno.
            PeriodRecords.ExcludedDay = SelectedDay;
            await PeriodRecords.ShowRangeAsync(Period.From, Period.To).ConfigureAwait(true);
        }
        await RefreshUndoAsync(CancellationToken.None).ConfigureAwait(true);
    }

    /// <summary>Qualcosa di scritto per il giorno scelto e non ancora salvato: la bozza o una modifica aperta del diario, la
    /// nota del giorno, i valori digitati nel comando in testa. Chi sposta o rilegge la schermata senza che l'utente l'abbia
    /// chiesto qui (la Home, GIO-6; il giorno nuovo; un cambio di gruppo) la lascia com'è.</summary>
    public bool HasWritingInProgress => JournalQuickEntry is { HasUnsavedWriting: true } || DayNote.CanSave || HasUnrecordedValues;

    /// <summary>Valori digitati nel comando in testa e non ancora registrati (le serie di una sessione, una misura).</summary>
    public bool HasUnrecordedValues => QuickAdd?.HasUnrecordedValues == true;

    [RelayCommand]
    private Task BackToTodayAsync() => SelectDayAsync(_dayBoundary.Today(_clock));

    /// <summary>"annulla": cancella la registrazione più recente del giorno scelto, con le serie salvate insieme a lei (l'evento del bus ricarica il resto).</summary>
    [RelayCommand(CanExecute = nameof(CanUndoLast))]
    private async Task UndoLastAsync()
    {
        // AsyncRelayCommand.ExecuteAsync non consulta CanExecute: la guardia sta anche qui.
        if (!CanUndoLast) return;
        var newest = (await ListSelectedDayAsync(CancellationToken.None).ConfigureAwait(true))
            .OrderByDescending(c => c.CompletedAtMs).FirstOrDefault();
        // Le serie salvate insieme se ne vanno insieme.
        if (newest is not null)
            foreach (var id in QuickAdd is { } panel && panel.RecordedTogether.Contains(newest.Id) ? panel.RecordedTogether : [newest.Id])
                await _completions.DeleteAsync(id).ConfigureAwait(true);
        if (QuickAdd is not null) await QuickAdd.LoadDayAsync().ConfigureAwait(true);
        await RefreshUndoAsync(CancellationToken.None).ConfigureAwait(true);
    }

    private async Task<IReadOnlyList<Completion>> ListSelectedDayAsync(CancellationToken ct)
    {
        if (Node is null) return [];
        // RangeOf è semiaperta, il filtro del servizio inclusivo al millisecondo: -1 ms.
        var (from, toExclusive) = _dayBoundary.RangeOf(SelectedDay);
        return await _completions.ListByHabitAsync(Node.Id, from, toExclusive.AddMilliseconds(-1), ct: ct).ConfigureAwait(true);
    }

    private async Task RefreshUndoAsync(CancellationToken ct)
    {
        _selectedDayHasRecords = (await ListSelectedDayAsync(ct).ConfigureAwait(true)).Count > 0;
        NotifyUndo();
    }

    private void NotifyUndo()
    {
        OnPropertyChanged(nameof(CanUndoLast));
        UndoLastCommand.NotifyCanExecuteChanged();
    }

    private async Task PushDaySummaryAsync(DateOnly date, CancellationToken ct)
    {
        var node = Node;
        if (node is null) return;
        var mags = await _completions.GetDailyMagnitudeAsync(node.Id, date.Year, date.Month, ct).ConfigureAwait(true);
        var dayMag = mags.FirstOrDefault(m => m.Date == date);
        var mag = dayMag?.Magnitude ?? 0m;
        string? durationText = null;
        // Enrich the aggregate with the primary metric's unit (Counter) or scale label (State) so the
        // strip reads "4 km" / "Good" instead of a bare number (R-daySummaryUnits).
        var (unitCode, unitLabel, scale, primaryMetric) = await ResolvePrimaryDisplayAsync(node, ct).ConfigureAwait(true);
        if (node.HabitType == HabitType.Counter && primaryMetric is not null)
        {
            // A Counter's displayed total is the primary metric's sum, not the occurrence count — same
            // semantics as CounterTodayContent/the Home row's TodayCounterTotal. Presence (below) still
            // comes from dayMag, so a metric-less day with a 0 sum doesn't fake a completion.
            var sums = await _completions.GetDailySumAsync(node.Id, primaryMetric.Id, date, date, ct).ConfigureAwait(true);
            var rawSum = sums.FirstOrDefault(s => s.Date == date)?.Sum ?? 0m;
            // A duration (Seconds) metric stores value_seconds; show the total in the metric's own unit
            // (90s on a "minutes" metric = 1.5), not the raw second count with a "minutes" label.
            var isDuration = primaryMetric.Type == MetricType.Seconds;
            mag = Recordum.Core.Formatting.SecondsDisplay.ConvertTotal(rawSum, isDuration, unitCode);
            // No time unit to convert into: mag is still raw seconds, so render it as h:mm:ss rather
            // than letting the strip print "720" where the records list reads "12:00" (W23-VF2).
            durationText = CounterTotalDisplay.AsRawDuration(isDuration, unitCode, mag);
        }
        // A State reads at every recorded value, 0 included (the guard on mag lives in the formatter): no completion, no label.
        var label = node.HabitType == HabitType.State && dayMag is null
            ? null
            : DaySummaryFormatter.Label(node.HabitType ?? HabitType.Action, mag, unitLabel, scale, durationText);
        var notes = await _noteService.ListByHabitAndDateAsync(node.Id, date, ct).ConfigureAwait(true);
        // Presence (a completion exists) drives the strip, not the value: a State 0 still counts (CR5).
        DayNote.SetDaySummary(dayMag is not null, label, notes.Count);
    }

    /// <summary>Resolves the primary (lowest SortOrder) metric's unit code and label (Counter) or scale labels
    /// (State) for the day-summary strip, plus the metric itself (Counter needs its id for the day sum).
    /// Returns nulls for other types or when none apply.</summary>
    private async Task<(string? unitCode, string? unitLabel, ScaleTemplate? scale, MetricDefinition? primary)> ResolvePrimaryDisplayAsync(HabitNode node, CancellationToken ct)
    {
        var type = node.HabitType ?? HabitType.Action;
        if (type is not (HabitType.Counter or HabitType.State)) return (null, null, null, null);

        var metrics = await _metrics.ListByHabitAsync(node.Id, ct: ct).ConfigureAwait(true);
        var primary = metrics.OrderBy(m => m.SortOrder).FirstOrDefault();
        if (primary is null) return (null, null, null, null);

        if (type == HabitType.Counter)
        {
            if (primary.UnitOfMeasureId is not { } uid) return (null, null, null, primary);
            var units = await _refData.ListUnitsAsync(ct).ConfigureAwait(true);
            var u = units.FirstOrDefault(x => x.Id == uid);
            return (u?.Code, u is not null ? Templates.UnitLabel.For(u) : null, null, primary);
        }

        // State
        if (primary.ScaleTemplateId is not { } sid) return (null, null, null, primary);
        var scales = await _refData.ListScalesAsync(ct).ConfigureAwait(true);
        var tmpl = scales.FirstOrDefault(s => s.Id == sid);
        return (null, null, tmpl, primary);
    }


    [RelayCommand]
    private void Export() => ExportRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Opens the column a "Oggi" strip affordance points at (Counter "+ Registra" → Cronologia,
    /// Journal write/quick-note → Diario/Note). Opening is a no-op when the column is already open.</summary>
    private void OnTodayStripAction(object? sender, TodayContentAction action)
    {
        var column = action switch
        {
            TodayContentAction.OpenDiario => HabitColumn.Diario,
            // Il composer nota veloce vive in Diario (Onda 2.4): prima puntava a Note, dove non c'e'.
            TodayContentAction.OpenQuickNote => HabitColumn.Diario,
            _ => HabitColumn.Cronologia, // OpenRecordModule
        };
        SetColumnFlag(column, true);
        if (column == HabitColumn.Diario) RequestWriting();
    }

    /// <summary>Dalla Home si è chiesto di registrare, e serve questa schermata: davanti va il posto dove si fa. Un'astinenza in
    /// corso propone la ricaduta; uno stato si registra nella testa, che c'è sempre.</summary>
    public void StartRecording()
    {
        if (QuickAdd is AbstinenceQuickAddViewModel abstinence) abstinence.RequestLapsePrompt();
        else if (JournalQuickEntry is not null) OnTodayStripAction(this, TodayContentAction.OpenDiario);
        else if (Node?.HabitType is HabitType.Action or HabitType.Counter) OnTodayStripAction(this, TodayContentAction.OpenRecordModule);
    }

    /// <summary>Test seam: OnTodayStripAction e' privato e normalmente arriva da un evento della fascia.</summary>
    internal void RaiseTodayStripActionForTest(TodayContentAction action) => OnTodayStripAction(this, action);
}
